using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Globalization;

namespace TokenScope;

sealed class Queries(SqliteConnection db,JsonElement a)
{
    static long ParseTime(string value,long fallback)
    {
        if(string.IsNullOrEmpty(value))return fallback;
        long ts=long.TryParse(value,out _)?Db.Time(value):
            DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var local)
                ?local.ToUnixTimeMilliseconds():0;
        if(ts is < 946684800000 or > 4102444800000)throw new ArgumentException(Locale.Text("请提供有效的日期或时间。","Enter a valid date or time."));
        return ts;
    }
    (long,long) Span(bool all=false)
    {
        if(a.Get("hours").ValueKind!=JsonValueKind.Undefined)
        {
            long hours=a.N("hours");
            if(hours is < 1 or > 24 || a.Get("days").ValueKind!=JsonValueKind.Undefined || a.S("from")!="" || a.S("to")!="")
                throw new ArgumentException(Locale.Text("小时数须为 1 到 24 的整数，不能与日期参数同时使用。","Use a whole number of hours from 1 to 24 without days, from or to."));
            long now=Db.Now;
            return (now-hours*3600000,now);
        }
        var day=new DateTimeOffset(DateTime.Today);
        long days=Math.Clamp(a.N("days"),1,3660);
        long start=ParseTime(a.S("from"),all && a.N("days")==0 ? 0 :day.AddDays(1-days).ToUnixTimeMilliseconds());
        long end=ParseTime(a.S("to"),day.AddDays(1).ToUnixTimeMilliseconds());
        if(start>=end)throw new ArgumentException(Locale.Text("结束时间须晚于开始时间。","The end time must be later than the start time."));
        return(start,end);
    }
    const string Filter="""
        AND (@p2='' OR s.id=@p2 COLLATE NOCASE OR s.profile=@p2 COLLATE NOCASE OR s.app=@p2 COLLATE NOCASE)
        AND (@p3='' OR f.project=@p3 COLLATE NOCASE)
        """;
    object[] Params(long start,long end)=>[start,end,a.S("channel"),a.S("project"),a.S("model"),a.Flag("estimated")?1:0];

    const string Sum="""
         coalesce(sum(n),0) AS requests,coalesce(sum(i),0) AS input,coalesce(sum(o),0) AS output,
         coalesce(sum(r),0) AS cacheRead,coalesce(sum(w),0) AS cacheWrite,coalesce(sum(i+o+r+w),0) AS tokens,
         round(100.0*sum(r)/nullif(sum(i+r+w),0),2) AS hit,round(sum(price),6) AS usd,
         coalesce(sum(n-priced),0) AS unpriced,coalesce(sum(CASE WHEN kind='context-estimate' THEN n ELSE 0 END),0) AS estimates
        """;
    // Use the same request subset for the totals, both grouping axes and drill-through.
    static string UsageSql(long start,long end,bool detail=false)
    {
        var hours=!detail && start%3600000==0 && end%3600000==0;
        return (hours?"SELECT e.*,f.sid,f.project,s.id as source,s.app,s.profile,s.env FROM hourly e":
            "SELECT e.fid,e.ts,e.ts AS last,e.rid,e.model,e.kind,e.i,e.o,e.r,e.w,1 AS n,e.price,(e.price IS NOT NULL) AS priced,f.sid,f.project,s.id AS source,s.app,s.profile,s.env FROM events e")
            +" JOIN files f ON f.id=e.fid JOIN sources s ON s.id=f.source WHERE e.ts>=@p0 AND e.ts<@p1 "
            +Filter+" AND (@p4='' OR e.model=@p4 COLLATE NOCASE) AND (@p5=1 OR e.kind!='context-estimate') "
            +(hours?"":"AND NOT EXISTS(SELECT 1 FROM events b WHERE b.rid=e.rid AND b.fid<e.fid)");
    }
    // A rolling hour rarely starts on the clock hour. Read the exact requests
    // once and share their per-file sums across all six breakdowns. temp is
    // private to this connection and lives only for this read transaction.
    void RollingHours(SqliteTransaction snapshot,long first,long end)
    {
        using var cmd=db.Cmd("""
            CREATE TEMP TABLE rolling AS
            SELECT min(ts) ts,model,kind,sum(i) i,sum(o) o,sum(r) r,sum(w) w,
                   sum(n) n,sum(price) price,sum(priced) priced,sid,project,source,app,profile,env
            FROM (
            """+UsageSql(first,end)+"""
            ) GROUP BY fid,model,kind,(ts-@p0)/3600000
            """,Params(first,end));
        cmd.Transaction=snapshot;
        cmd.ExecuteNonQuery();
    }
    public object Usage(bool ui)
    {
        var (start,end)=Span();
        long hours=ui && a.Flag("hourBuckets") && end-start==86400000 ? 24 : a.N("hours");
        bool rolling=hours>0 && start%3600000!=0;
        var args=Params(start,end);
        var priorStart=start-(end-start);
        // A background import can finish between queries. Hold one read snapshot for the charts and tables.
        if(rolling)db.Run("PRAGMA temp_store=MEMORY");
        using var snapshot=db.BeginTransaction(deferred:true);
        if(rolling)RollingHours(snapshot,ui?priorStart:start,end);
        var core=rolling?" FROM temp.rolling WHERE ts>=@p0 AND ts<@p1 ":" FROM ("+UsageSql(start,end)+") ";
        var total=snapshot.Rows("SELECT "+Sum+core,args)[0];
        var prior=Params(priorStart,start);
        var previous=ui?snapshot.Rows("SELECT "+Sum+core,prior)[0]:null;
        var groups="count(distinct sid) AS sessions,"+Sum;
        var models=snapshot.Rows("SELECT model AS name,"+groups+core+"GROUP BY model COLLATE NOCASE ORDER BY tokens DESC,model",args);
        var channels=snapshot.Rows("SELECT source AS name,app,profile,env,"+groups+core+"GROUP BY source ORDER BY tokens DESC,source",args);
        var projects=snapshot.Rows("SELECT project AS name,"+groups+core+"GROUP BY project COLLATE NOCASE ORDER BY tokens DESC,project",args);
        var channelModels=snapshot.Rows("SELECT source,app,profile,env,model,"+groups+core+"GROUP BY source,model COLLATE NOCASE ORDER BY tokens DESC,source,model",args);
        string step=end-start<=86400000?"%H":end-start>86400000L*100?"%Y-%m":"%Y-%m-%d";
        // Elapsed hours are anchored to the query start, including the minutes
        // and seconds. A local clock hour may occur twice on DST transitions.
        var bucket=hours>0?"CAST((ts-@p0)/3600000 AS INTEGER)":"strftime('"+step+"',ts/1000,'unixepoch','localtime')";
        var trend="SELECT "+bucket+" AS bucket,"+Sum+core+"GROUP BY bucket ORDER BY bucket";
        var series=snapshot.Rows(trend,args);
        var comparison=ui?snapshot.Rows(trend,prior):null;
        // Roll back the temporary table before returning a pooled connection.
        if(rolling)snapshot.Rollback();else snapshot.Commit();
        return new{start,end,hours,total,previous,models,channels,projects,channelModels,series,comparison,
            basis="USD estimates from local rates. Unpriced requests omitted from USD. Context estimates excluded by default."};
    }
    public object Sources(bool ui)
    {
        var rows=db.Rows("""
            WITH stats AS (SELECT fid,sum(n) n,sum(n-priced) missing,sum(i+o+r+w) tokens,max(last) latest,
             sum(CASE WHEN kind='context-estimate' THEN n ELSE 0 END) estimates FROM hourly GROUP BY fid)
            SELECT s.id,s.app,s.env,s.profile,s.enabled,s.status,s.checked,s.excluded,
            count(distinct nullif(f.sid,'')) sessions,coalesce(sum(stats.n),0) requests,
            coalesce(sum(stats.estimates),0) estimates,coalesce(sum(stats.missing),0) unpriced,
            coalesce(sum(CASE WHEN f.error<>'' THEN 1 ELSE 0 END),0) errors,
            coalesce(sum(f.bad),0) bad,coalesce(sum(f.skipped),0) skipped,max(stats.latest) latest,
            sum(CASE WHEN f.sid<>'' AND stats.n IS NULL THEN 1 ELSE 0 END) empty
            """+(ui?",s.root ":" ")+"""
             FROM sources s LEFT JOIN files f ON s.id=f.source LEFT JOIN stats ON stats.fid=f.id
             GROUP BY s.id ORDER BY s.app,s.env,s.profile
            """);
        return rows;
    }
    public object Health(Indexer index)
    {
        var totals=db.Rows("""
        SELECT count(DISTINCT nullif(sid,'')) sessions,sum(bad) bad,sum(error<>'') errors,
            (SELECT count(*) FROM sources) sources,(SELECT sum(n) FROM hourly) requests,
            (SELECT sum(n-priced) FROM hourly WHERE kind<>'context-estimate') unpriced,
            (SELECT sum(n) FROM hourly WHERE kind='context-estimate') estimates,
            (SELECT count(*) FROM events)-(SELECT coalesce(sum(n),0) FROM hourly) duplicates
        FROM files
        """)[0];
        var missing=db.Rows("SELECT model,count(distinct fid) AS sessions,sum(n) AS requests FROM hourly WHERE priced<n AND kind<>'context-estimate' GROUP BY model ORDER BY requests DESC LIMIT 80");
        var issues=db.Rows("SELECT sid,source,error,bad FROM files WHERE error<>'' OR bad>0 LIMIT 100");
        return new{progress=index.Progress,totals,missing,issues,lastScan=db.Pref("lastScan","0"),bytes=new FileInfo(Db.Data).Length};
    }
    List<Dictionary<string,object?>> MatchingUsage(long start,long end)
    {
        var sql=UsageSql(start,end);
        return db.Rows("""
          SELECT t.sid AS id,t.project,f.parent,
            CASE WHEN count(distinct t.model)>1 THEN @p7 ELSE max(t.model) END AS model,
            max(t.last) AS modified,t.source,t.app,t.profile,t.env,
            sum(t.n) requests,sum(t.i+t.o+t.r+t.w) tokens,round(sum(t.price),6) usd,
            sum(CASE WHEN t.kind='context-estimate' THEN t.n ELSE 0 END) estimates,
            (stars.sid IS NOT NULL) AS starred
          FROM (
          """+sql+"""
          ) t JOIN files f ON f.id=t.fid LEFT JOIN stars ON stars.sid=t.sid
          WHERE t.sid<>'' AND (@p6=0 OR stars.sid IS NOT NULL)
          GROUP BY t.sid ORDER BY modified DESC,t.sid
          """,[..Params(start,end),a.Flag("starred")?1:0,Locale.Text("多个模型","Multiple models")]);
    }
    public object Search(IReadOnlyDictionary<string,string>? titles=null)
    {
        var (start,end)=Span(true);
        string q=a.S("query");
        var rows=a.Flag("usageOnly")?MatchingUsage(start,end):db.Rows("""
          WITH totals AS (
           SELECT fid,sum(n) as requests,sum(i+o+r+w) as tokens,round(sum(price),5) usd,
             sum(CASE WHEN kind='context-estimate' THEN n ELSE 0 END) estimates
           FROM hourly GROUP BY fid)
          SELECT f.sid AS id,f.project,f.parent,f.model,f.modified,f.source,s.app,s.profile,s.env,
            coalesce(sum(t.requests),0) requests,coalesce(sum(t.tokens),0) tokens,sum(t.usd) usd,coalesce(sum(t.estimates),0) estimates,
            (stars.sid IS NOT NULL) AS starred
          FROM files f JOIN sources s ON f.source=s.id LEFT JOIN totals t ON t.fid=f.id
          LEFT JOIN stars ON stars.sid=f.sid
          WHERE f.sid<>'' AND f.modified>=@p0 AND f.modified<@p1
          """+" "+Filter+"""
           AND (@p4='' OR EXISTS(SELECT 1 FROM hourly h WHERE h.fid=f.id AND h.model=@p4 COLLATE NOCASE))
           AND (@p5=0 OR stars.sid IS NOT NULL)
           GROUP BY f.sid ORDER BY max(f.modified) DESC
          """,start,end,a.S("channel"),a.S("project"),a.S("model"),a.Flag("starred")?1:0);
        int offset=(int)Math.Clamp(a.N("offset"),0,1000000);
        int limit=a.N("limit")>0?(int)Math.Min(a.N("limit"),100):40;
        if(titles!=null)foreach(var row in rows)row["title"]=titles.GetValueOrDefault((string)row["id"]!,"");
        if(!string.IsNullOrWhiteSpace(q))
            rows=rows.Where(r=>new[]{"id","model","project","source","title"}.Any(k=>r.GetValueOrDefault(k) is string v && v.Contains(q,StringComparison.OrdinalIgnoreCase))).ToList();
        return new{count=rows.Count,offset,items=rows.Skip(offset).Take(limit)};
    }
    public object Session()
    {
        string id=a.S("id");
        var file=db.Rows("SELECT sid AS id,parent,project,model,source,min(started) AS started,max(modified) AS modified,sum(bad) AS bad,sum(skipped) AS skipped FROM files WHERE sid=@p0 AND sid<>'' GROUP BY sid",id).FirstOrDefault()
            ??throw new ArgumentException(Locale.Text("找不到该会话。","Session not found."));
        var total=db.Rows("SELECT "+Sum+" FROM hourly e JOIN files f ON f.id=e.fid WHERE f.sid=@p0",id)[0];
        var children=db.Rows("SELECT sid AS id,project,model,max(modified) AS modified FROM files WHERE parent=@p0 GROUP BY sid ORDER BY modified DESC LIMIT 100",id);
        if(a.Flag("usageOnly"))
        {
            var (start,end)=Span();
            object[] bounds=[..Params(start,end),id];
            const string same=" AND f.sid=@p6";
            total=db.Rows("SELECT "+Sum+" FROM ("+UsageSql(start,end)+same+")",bounds)[0];
            var rows=db.Rows("""
                SELECT ts,model,i AS input,o AS output,r AS cacheRead,w AS cacheWrite,price AS usd,kind
                FROM (
                """+UsageSql(start,end,true)+same+") ORDER BY ts DESC,rid LIMIT @p7 OFFSET @p8",
                [..bounds,a.N("limit")>0?Math.Min(100,a.N("limit")):40,Math.Clamp(a.N("offset"),0,1000000)]);
            return new{file,total,children,requests=rows};
        }
        var requests=db.Rows("""
             SELECT ts,model,i AS input,o AS output,r AS cacheRead,w AS cacheWrite,price AS usd,kind
             FROM usage WHERE sid=@p0 ORDER BY ts DESC LIMIT @p1 OFFSET @p2
             """,id,a.N("limit")>0?Math.Min(100,a.N("limit")):40,Math.Clamp(a.N("offset"),0,1000000));
        return new{file,total,children,requests};
    }
    public object Recent()=>db.Rows("""
        SELECT e.ts,e.model,i AS input,o AS output,r AS cacheRead,w AS cacheWrite,price AS usd,
            f.sid AS id,project,source,s.app,s.profile,s.env,kind
        FROM events e JOIN files f ON f.id=e.fid JOIN sources s ON s.id=f.source WHERE @p0=@p1
        """+" "+Filter+" AND NOT EXISTS(SELECT 1 FROM events b WHERE b.rid=e.rid AND b.fid<e.fid) ORDER BY ts DESC LIMIT 60",0,0,a.S("channel"),a.S("project"));
}
