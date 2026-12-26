let NAV,METRICS,SHORT,sections,toolLabels;
function refreshLabels(){
 NAV={overview:T('用量概览'),live:T('实时监控'),sessions:T('会话库'),analysis:T('用量分析'),experiments:T('对比实验'),health:T('数据健康'),settings:T('设置')};
 METRICS={tokens:T('Token 总量'),requests:T('请求数'),hit:T('缓存命中率'),usd:T('预估费用')};
 SHORT={tokens:T('Token'),requests:T('请求'),hit:T('缓存'),usd:T('费用')};
 sections={general:[T('常规'),'settings'],channels:[T('渠道管理'),'layers'],capture:[T('自动采集'),'live'],ai:[T('本地 AI'),'console'],privacy:[T('数据与隐私'),'shield']};
 toolLabels={get_usage:T('用量汇总'),search_sessions:T('会话检索'),get_session:T('会话详情'),analyze_cache:T('缓存分析'),compare_models:T('模型对比'),list_sources:T('列出渠道'),diagnose:T('诊断数据'),sync_now:T('立即同步'),open_view:T('打开应用页面')};
}
refreshLabels();
const S={page:'overview',period:'today',channel:'',metric:'tokens',project:'',model:'',q:'',lib:'all',tab:'overview',sid:'',offset:0,detailOffset:0,group:'channels',mixGroup:'models',sortBy:'tokens',descending:true,expanded:'',settings:'general',tool:'get_usage',arg:'{\n  "hours": 24\n}',output:'',labA:'',labB:'',labGroup:'models',protocol:'mcp',health:'all',compare:true,live:true,estimated:false};
let boot=null,progress={},seq=0,epoch=0,payload=null,scope=[],session=null,toastTimer,chartData=[],lastRun=0;
const calls=new Map();
function call(method,args={}){
  return new Promise((resolve,reject)=>{
    const id=++seq;
    const timer=setTimeout(()=>{calls.delete(id);reject(new Error(T('读取超时，请重试。')))},45000);
    calls.set(id,{resolve,reject,timer});
    chrome.webview.postMessage({id,method,args});
  })
}
function toast(msg){
  clearTimeout(toastTimer);$('#toast').textContent=msg;$('#toast').classList.add('show');
  toastTimer=setTimeout(()=>$('#toast').classList.remove('show'),2800);
}
function fail(e){
  document.body.dataset.failure=String(e?.message||e).slice(0,120);toast(document.body.dataset.failure);
  if(!renderedPage)$('#shell').innerHTML=`<div class="empty">${esc(document.body.dataset.failure)}${button('retry',T('重试'),'reset')}</div>`;
}
window.addEventListener('error',e=>fail(e.error||e.message));
window.addEventListener('unhandledrejection',e=>fail(e.reason));
const fmt=n=>(+n||0).toLocaleString('en-US',{maximumFractionDigits:2});
const compact=n=>n==null?'—':n>=1e9?fmt(n/1e9)+'B':n>=1e6?fmt(n/1e6)+'M':n>=10000?fmt(n/1000)+'K':fmt(n);
const cash=n=>n==null?'—':n>0&&n<.01?'<$0.01':'$'+(+n).toLocaleString('en-US',{maximumFractionDigits:2,minimumFractionDigits:2});
const pct=n=>n==null?'—':fmt(n)+'%';
const value=(k,n)=>k==='usd'?cash(n):k==='hit'?pct(n):k==='requests'?fmt(n):compact(n);
const pad=x=>String(x).padStart(2,'0');
const when=(n,full=false)=>{
 if(!+n)return '—';const d=new Date(+n);
 return (full?d.getFullYear()+'/':'')+pad(d.getMonth()+1)+'/'+pad(d.getDate())+' '+pad(d.getHours())+':'+pad(d.getMinutes())
};
function dateText(d){return d.getFullYear()+'-'+pad(d.getMonth()+1)+'-'+pad(d.getDate())}
function day(n){const d=new Date();d.setDate(d.getDate()+n);return dateText(d)}
S.from=day(-6);S.to=day(0);
function period(){
 if(S.period==='24h')return {hours:24};
 if(S.period==='all')return {from:dateText(new Date(+boot.firstUsage||Date.now())),to:day(1)};
 if(S.period==='calendar'){
   const end=new Date(S.to+'T00:00:00');end.setDate(end.getDate()+1);
   return {from:S.from,to:dateText(end)}
 }
 return {days:{today:1,week:7,month:30}[S.period]}
}
const filter=()=>({...period(),channel:S.channel,project:S.project,model:S.model,estimated:S.estimated});
const displayedFilter=()=>({...payload.filters,from:payload.start,to:payload.end});
const over=()=>['overview','analysis','experiments'].includes(S.page);
const empty=(label=T('这段时间没有用量记录'))=>`<div class="empty">${icon('box')}${esc(label)}</div>`;
const profileName=x=>x.profile.startsWith('windows-history-')?T('Windows 历史归档'):x.profile;
const channelName=x=>x?x.app+(x.profile==='default'?'':' · '+profileName(x))+' · '+(x.env==='Windows'?'Windows':'WSL'):T('全部渠道');
const sourceName=id=>channelName(boot.sources.find(x=>x.id===id))||id;
function options(key,arr,v,all='',cl=''){
 const items=all?[['',all],...arr]:arr;
 choices.set(key,{items,value:v,title:all||({tool:T('选择工具'),labA:T('选择第一组'),labB:T('选择第二组')})[key]});
 const label=items.find(x=>x[0]===v)?.[1]||all;
 return `<button name="${key}" class="ts-picker ${cl}" aria-haspopup="listbox" aria-expanded="false" data-select="${key}" aria-label="${esc(choices.get(key).title+' · '+label)}">${key==='channel'?icon('layers',15):''}<span>${esc(label)}</span>${icon('down',13)}</button>`;
}
const channelSelect=()=>options('channel',boot.sources.map(x=>[x.id,channelName(x)]),S.channel,T('全部渠道'));
const section=(title,content,tools='')=>`<section class="card ts-wrap"><div class="pair"><h2>${title}</h2>${tools}</div>${content}</section>`;
const clip=s=>`<span class="clip" title="${esc(s)}">${esc(s)}</span>`;
const row=(t,sub,ctrl)=>`<div class="ts-row"><div><b>${t}</b><p>${sub}</p></div>${ctrl}</div>`;
const toggle=(id,on,txt,act='toggle')=>fillUI(on?eui.toggleOn:eui.toggleOff,{LABEL:esc(txt),ID:esc(id)}).replace('data-act="toggle"',`data-act="${act}"`);
function status(){
 return progress.busy?(progress.total?T('正在同步 ')+progress.done+' / '+progress.total:T('正在检查本地文件…')):!boot.auto?T('自动采集已暂停'):T('上次同步 ')+when(progress.finished||boot.lastScan);
}
function side(){
 const nav=k=>`<button class="nav ${S.page===k?'on':''}" title="${NAV[k]}" ${actions('page',k)}>${icon(k)}${NAV[k]}</button>`;
 return `<aside>
 <nav class="navset">${Object.keys(NAV).slice(0,-1).map(nav).join('')}</nav>
 <div class="project-list"><div class="pair sidehead"><span>${T('最近活跃项目')}</span>${S.project?link('project',T('全部')):''}</div>
 ${scope.slice(0,5).map(p=>`<button class="nav ${S.project===p.name?'on':''}" title="${esc(p.name)}" ${actions('project',p.name)}>${icon('folder',16)}<span class="label">${esc(p.name)}</span></button>`).join('')}</div>
 <div class="side-bottom"><button class="ts-status" data-act="page" data-id="health"><span class="row">${dot('var(--ink)')}${boot.auto?T('本地采集'):T('手动采集')}</span><small id="syncState">${status()}</small></button>
 <div class="pair sidefoot">${nav('settings')}${ico('settings','console',T('本地 AI'),'ai')}${ico('theme',boot.theme==='dark'?'sun':'moon',T('切换主题'))}</div></div></aside>`;
}
function top(){
 const go=button('sync',progress.busy?T('同步中…'):T('立即同步'),'reset','primary');
 const periodSwitch=segment('period',[['today',T('今天')],['24h',T('近 24 小时')],['week',T('近 7 天')],['month',T('近 30 天')],['all',T('全部')],['calendar',icon('calendar'),T('自定义日期')]],S.period);
 const scoped=S.page==='sessions'&&S.recent;
 const tools=over()?channelSelect()+options('model',boot.modelCatalog.map(m=>[m,m]),S.model,T('全部模型'))+periodSwitch+button('export',T('导出'),'download','primary'):S.page==='live'?channelSelect()+button('pause',S.live?T('暂停刷新'):T('继续刷新'),S.live?'pause':'play','primary'):
 S.page==='health'?button('settings',T('渠道管理'),'layers','', 'channels')+go:S.page==='sessions'?button('settings',T('管理渠道'),'layers','','channels')+go:'';
 let filters=(over()&&payload.hours?`<span class="ts-mini" id="rollingRange">${when(payload.start)} – ${when(payload.end)} · ${T('每分钟更新')}</span>`:'')+
 (over()&&S.period==='calendar'?button('dateRange',S.from+'  —  '+S.to,'calendar','small'):'')+
 (S.project&&['overview','analysis','sessions','experiments','live'].includes(S.page)&&!scoped?button('project',esc(S.project),'close','small'):'')+
 (over()&&(S.channel||S.model||S.project)?link('clearFilters',T('清除筛选'),'close'):'');
 return `<div class="pair topbar ${over()?'stats-bar':''}"><div class="row heading"><h1>${NAV[S.page]}</h1></div><div class="row top-actions">${tools}</div></div>${scoped?scopeBar():filters?`<div class="ts-forms" style="margin-bottom:14px">${filters}</div>`:''}`;
}
function kpis(d){
 return `<div class="kpis">${Object.entries(METRICS).map(([k,label])=>{
 const x=d.total[k],p=d.previous?.[k],delta=x==null||p==null||!p?null:(k==='hit'?x-p:(x-p)/p*100);
 const note=k==='usd'&&d.total.unpriced?fmt(d.total.unpriced)+T(' 次请求缺少单价',d.total.unpriced):delta==null?T('暂无同期数据'):(delta>0?'↑ ':delta<0?'↓ ':'')+fmt(Math.abs(delta))+(k==='hit'?' pp':'%')+T('   较上期');
 return `<button class="kpi" ${actions('metric',k)} aria-pressed="${k===S.metric}" title="${k==='usd'?T('有单价的请求合计，非实际扣款'):fmt(x)}">
 ${fillUI(eui.stat,{DESCRIPTION:label,VALUE:value(k,x)})}<span class="row foot">${note}</span></button>`;
 }).join('')}</div>`;
}
function summary(items){
 return `<div class="summary">${items.map(([k,v])=>`<div><small>${k}</small><strong>${v}</strong></div>`).join('')}</div>`;
}
function series(d,prev){
 let a=prev?d.comparison:d.series;
 const span=d.end-d.start, t0=d.start-(prev?span:0);
 const byHour=span<=864e5,byMonth=span>864e7;
 const b=new Map(a.map(x=>[x.bucket,x]));
 if(d.hours)return Array.from({length:d.hours},(_,i)=>{
   const ts=t0+i*3600000;
   return {key:i,label:when(ts).slice(-5),range:when(ts)+' – '+when(ts+3600000),y:b.get(i)?.[S.metric]??0,future:false};
 });
 const results=[];
 let t=new Date(t0);
 while(+t<t0+span && results.length<400){
  const key=byHour?pad(t.getHours()):dateText(t).slice(0,byMonth?7:10);
  results.push({key,label:byHour?key+':00':byMonth?key:key.slice(5).replace('-','/'),y:b.get(key)?.[S.metric]??0,future:+t>Date.now()});
  if(byHour)t.setHours(t.getHours()+1);else if(byMonth){t.setDate(1);t.setMonth(t.getMonth()+1)}else t.setDate(t.getDate()+1);
 }
 return results;
}
function chart(d){
 const now=series(d,false),prev=series(d,true);
 chartData=now.map((el,i)=>({...el,previous:prev[i]?.y}));
 const max=S.metric==='hit'?100:Math.max(1,...now.map(x=>x.y),...(S.compare?prev:[]).map(x=>x.y))*1.12;
 const x=i=>54+i*623/Math.max(1,now.length-1),y=v=>194-172*v/max;
 const line=arr=>arr.filter(d=>!d.future).map((p,i)=>(i?'L':'M')+x(i)+','+y(p.y)).join(' ');
 const n=now.filter(x=>!x.future).length;
 const ticks=[0,1,2,3,4].map(i=>`<line class="ts-grid" x1="54" x2="677" y1="${y(i*max/4)}" y2="${y(i*max/4)}"/><text class="ts-axis" x="47" y="${y(i*max/4)+4}" text-anchor="end">${S.metric==='hit'?i*25+'%':(S.metric==='usd'?'$':'')+compact(Math.round(i*max/4))}</text>`).join('');
 return `<section class="card trend" style="--series:var(--ink)"><div class="pair section-head"><h2>${T('用量趋势')}</h2>${segment('metric',Object.entries(SHORT),S.metric)}</div>
 <div class="row legendrow"><span class="row"><i class="keyline"></i>${d.hours?T('当前 24 小时'):T('当前时段')}</span><button class="row ${S.compare?'':'off'}" data-act="compare"><i class="keyline dashed"></i>${d.hours?T('前 24 小时'):T('上一时段')}</button></div>
 <div class="ts-graph"><svg viewBox="0 0 704 225" preserveAspectRatio="none"><defs><linearGradient id="area" x1="0" x2="0" y1="0" y2="1"><stop stop-color="var(--ink)" stop-opacity=".105"/><stop stop-color="var(--ink)" offset="1" stop-opacity="0"/></linearGradient></defs>
 ${ticks}${S.compare?`<path d="${line(prev)}" stroke="var(--axis)" stroke-width="1.5" fill="none" stroke-dasharray="4 5"/>`:''}
 ${n?`<path d="${line(now)} L${x(n-1)},194 L54,194Z" fill="url(#area)"/><path d="${line(now)}" stroke="var(--ink)" fill="none" stroke-linejoin="round" stroke-width="2.3"/><circle cx="${x(n-1)}" cy="${y(now[n-1].y)}" r="3.3" fill="var(--ink)"/>`:''}
 ${now.map((e,i)=>`${i%Math.ceil(now.length/7)===0?`<text x="${x(i)}" y="219" class="ts-axis" text-anchor="middle">${e.label}</text>`:''}<rect data-bin="${i}" fill="transparent" x="${x(i)-311/Math.max(1,now.length-1)}" width="${625/Math.max(1,now.length-1)}" height="205"/>`).join('')}</svg>
 <div class="ts-tooltip" hidden></div></div></section>`;
}
function table(head,rows){
 return rows.length?`<div class="ts-table"><table><thead><tr>${head.map(x=>`<th>${x}</th>`).join('')}</tr></thead><tbody>${rows.join('')}</tbody></table></div>`:empty();
}
const tr=(cols,act='',id='')=>`<tr ${act?actions(act,id)+' tabindex="0"':''}>${cols.map(x=>`<td>${x}</td>`).join('')}</tr>`;
function note(t){
 const missing=t.unpriced?fmt(t.unpriced)+T(' 次请求缺少单价，未计入费用。',t.unpriced):'';
 const star=t.unpriced&&t.unpriced<t.requests?T('星号表示费用不完整。'):'';
 const estimate=t.estimates?T('包含 ')+fmt(t.estimates)+T(' 条上下文估算。'):T('上下文估算默认不计入统计。');
 return `<div class="ts-caption">${T('按本地单价估算。')}${missing}${star}${estimate}</div>`;
}

function experiments(d){
 const items=d[S.labGroup],model=S.labGroup==='models';
 const choices=items.map(x=>[x.name,model?x.name:channelName(x)]);
 if(!items.length)return empty();
 const a=items.find(x=>x.name===S.labA)||items[0],b=items.find(x=>x.name===S.labB)||items[1]||items[0];
 const pane=(x,key)=>`<div class="card ts-wrap ts-compare">${options(key,choices,x.name,'','ts-select')}
 ${[[T('请求数'),fmt(x.requests)],[T('Token 总量'),compact(x.tokens)],[T('平均每次输入'),fmt(Math.round((x.input+x.cacheRead+x.cacheWrite)/x.requests))],[T('平均每次输出'),fmt(Math.round(x.output/x.requests))],[T('缓存命中率'),pct(x.hit)],[T('预估费用'),cash(x.usd)],[T('缺价请求'),fmt(x.unpriced)]].map(([k,v])=>`<div class="pair data-line"><span>${k}</span><b>${v}</b></div>`).join('')}
 ${button('drill',T('查看相关会话'),'sessions','',S.labGroup+'|'+x.name)}</div>`;
 return `<div class="stack"><div class="ts-wide">${segment('labGroup',[['models',T('比较模型')],['channels',T('比较渠道')]],S.labGroup)}
 <small>${T('同一时段的历史记录 · 不发起新请求')}</small></div>${items.length===1?empty(T('当前筛选下只有一组数据，请扩大时间范围或切换渠道。')):`<div class="ts-halves">${pane(a,'labA')}${pane(b,'labB')}</div>`}
 <div class="ts-notice">${T('历史任务的上下文和难度可能不同，单次均值仅用于观察用量差异。')}</div></div>`;
}
function requestTable(rows,live=false){
 return table(live?[T('时间'),T('渠道 · 项目'),T('模型'),T('普通输入'),T('读取'),T('写入'),T('输出'),T('预估费用')]:[T('时间'),T('模型'),T('输入'),T('读取'),T('写入'),T('输出'),T('费用')],
 rows.map(x=>tr([when(x.ts),...(live?[clip(channelName(x))+clip(x.project)]:[]),clip(x.model)+(x.kind==='log'?'':`<small>${x.kind==='context-estimate'?T('上下文估算'):T('会话时间')}</small>`),fmt(x.input),fmt(x.cacheRead),fmt(x.cacheWrite),fmt(x.output),cash(x.usd)],live?'session':'' ,x.id)));
}
function liveView(rows){
 return `<div class="stack"><div class="ts-wide"><span class="row">${dot('var(--ink)')}${S.live?T('最近请求'):T('已暂停刷新')}<small>${T('每 10 秒刷新索引结果')}</small></span>${button('sync',T('立即同步'),'reset')}</div>
 <div class="card table-card">${requestTable(rows,true)}</div></div>`;
}
function pager(count,start,action,size=40){
 return `<div class="ts-page"><small>${count?fmt(start+1)+'–'+fmt(Math.min(start+size,count))+' / '+fmt(count):T('无记录')}</small>
 <div class="row"><button class="ico" ${actions(action,'-1')} aria-label="${T('上一页')}" ${start===0?'disabled':''}>${icon('left')}</button><button class="ico" ${actions(action,'1')} aria-label="${T('下一页')}" ${start+size>=count?'disabled':''}>${icon('right')}</button></div></div>`;
}
function detail(d,pick){
 if(!d)return empty(T('请选择会话'));
 const {file:f,total:t,requests:r,children}=d;
 let body='';
 if(S.tab==='overview'){
   body=`<div class="stack">${note(t)}
    <div>${[[T('普通输入'),t.input],[T('缓存读取'),t.cacheRead],[T('缓存写入'),t.cacheWrite],[T('输出'),t.output]].map(([k,v])=>`<div class="ts-x"><div class="pair"><span>${k}</span><b>${fmt(v)}</b></div>${track(t.tokens?v/t.tokens*100:0)}</div>`).join('')}</div>
    <div>${[[T('所属项目'),pick?.project||f.project],[S.recent?T('筛选内模型'):T('最近模型'),pick?.model||f.model||T('未记录')],[T('来源'),sourceName(pick?.source||f.source)],[T('会话起止时间'),when(f.started,true)+' — '+when(f.modified,true)],[T('会话 ID'),f.id]].map(([k,v])=>`<div class="pair data-line"><span>${k}</span><span class="shorten" title="${esc(v)}">${esc(v)}</span></div>`).join('')}</div></div>`;
 }
 if(S.tab==='requests')body=requestTable(r)+pager(t.requests,S.detailOffset,'reqPage');
 if(S.tab==='related')body=`<div>${f.parent?row(T('父会话'),esc(f.parent),button('jump',T('查看'),'right','',f.parent)):''}${children.map(x=>row(esc(x.project+' · '+x.model),when(x.modified)+' · '+esc(x.id),button('jump',T('查看'),'right','',x.id))).join('')}${!children.length&&!f.parent?empty(T('没有记录父子关系')):''}</div>`;
 if(S.tab==='content'){
   const msg=d.text;
   body=!boot.content?`<div class="body-opt">${icon('shield',26)}<h3>${T('正文读取已关闭')}</h3><p>${T('开启后，仅在查看时读取原始日志中的对话文本。正文不进入数据库或 AI 接口。')}</p>${button('settings',T('前往隐私设置'),'right','','privacy')}</div>`:
    `<div><div class="ts-notice">${esc(msg.notice)}</div>${msg.messages.map(x=>`<b>${x.role==='user'?T('你'):T('助手')}</b><p class="ts-long">${esc(x.body)}</p>`).join('')||empty(T('未找到可显示的文本'))}</div>`;
 }
 return `<div class="ts-sess"><div class="pair"><h2>${esc(pick?.title||(pick?.project||f.project)+' · '+(pick?.model||f.model||T('未记录模型')))}</h2><span class="row">${ico('star','star',pick?.starred?T('取消收藏'):T('添加收藏'),f.id)}${ico('copyId','copy',T('复制会话 ID'),f.id)}</span></div>
 <div class="row ts-mini">${pick?.starred?T('★ 已收藏 · '):''}${S.recent?T('筛选内用量 · '):''}${esc(sourceName(pick?.source||f.source))} · ${when(pick?.modified||f.modified,true)}</div>
 <div class="card">${summary([[T('请求'),fmt(t.requests)],[T('Token'),compact(t.tokens)],[T('命中率'),pct(t.hit)],[T('预估费用'),cash(t.usd)]])}</div>
 <div class="ts-tabs">${segment('detailTab',[['overview',T('摘要')],['requests',T('请求明细')],...(!S.recent?[['related',T('关联会话')],['content',T('对话正文')]]:[])],S.tab)}${S.recent?link('jump',T('完整会话'),'right',f.id):''}</div>
 ${t.estimates?`<div class="ts-notice">${T('该来源仅有上下文占用估算，无法还原真实输入、输出和费用。')}</div>`:''}${body}</div>`;
}
function library(d){
 return `<div class="library"><div class="lib-tools"><label class="find">${icon('search',16)}<input type="text" autocomplete="off" spellcheck="false" aria-label="${T('搜索会话')}" placeholder="${T('搜索标题、项目、模型或会话 ID')}" name="q" value="${esc(S.q)}">${S.q?ico('clearQuery','close',T('清除搜索')):''}</label>
 ${S.recent?'':channelSelect()}${segment('libType',[['all',T('全部')],['star',T('收藏')]],S.lib)}</div>
 <div class="library-grid"><div class="inbox-wrap">${pager(d.count,S.offset,'libPage')}<div class="inbox">
 ${d.items.map(x=>`<button class="session-pick ${x.id===S.sid?'selected':''}" ${actions('pick',x.id)}>
 <span class="session-mark">${icon(x.starred?'star':x.parent?'branch':'sessions',16)}</span><span class="inbox-copy"><b>${esc(x.title||x.project+' · '+(x.model||x.app))}</b>
 <small>${esc(channelName(x))}</small><small>${when(x.modified)}　${x.requests?compact(x.tokens)+(x.estimates?T(' 估算'):' '+T('Token',x.tokens)):T('无用量')}</small></span></button>`).join('')||empty(T('没有匹配的会话'))}</div></div>
 <article class="session-pane">${detail(session,d.items.find(x=>x.id===S.sid))}</article></div></div>`;
}
function sourceState(x){return !x.enabled?T('已暂停'):x.status==='offline'?T('离线'):x.errors||x.bad||x.status!=='online'?T('待检查'):x.estimates?T('估算'):!x.requests?T('暂无用量'):T('正常')}
function channels(edit){
 const active=boot.sources.filter(x=>S.health==='all'||(S.health==='win'&&x.env==='Windows')||(S.health==='wsl'&&x.env!=='Windows')||(S.health==='issues'&&sourceState(x)!==T('正常')));
 return `<section class="card ts-wrap"><div class="ts-wide"><h2>${edit?T('采集渠道'):T('渠道状态')} · ${active.length}</h2>${segment('healthTab',[['all',T('全部')],['win','Windows'],['wsl','WSL'],['issues',T('需关注')]],S.health)}</div>
 <div class="ts-caption">${edit?T('暂停后保留历史用量。新渠道会在下次扫描时自动发现。'):T('同一请求按来源去重。WSL 离线时保留上次同步结果。')}</div>
 <div class="ts-channels">${active.map(x=>`<div class="ts-row"><div><b>${esc(x.app)}${x.profile==='default'?'':' · '+esc(profileName(x))}</b><p>${esc(x.env)}</p>
 ${edit?`<button class="ts-path-link" data-source-info="${esc(x.id)}">${T('本地路径')} ${icon('right',12)}</button>`:''}</div>
 <div>${fmt(x.sessions)} ${T('个会话',x.sessions)}<p>${fmt(x.requests)} ${T('条用量',x.requests)}</p></div>
 <div class="ts-seen">${when(x.latest)}<p>${T('最近请求')}</p></div><div>${sourceState(x)}<p>${x.errors?fmt(x.errors)+T(' 个文件异常',x.errors):x.estimates?T('上下文占用'):x.empty?fmt(x.empty)+T(' 个无用量'):T('已索引')}</p></div>
 ${edit?toggle(x.id,!!x.enabled,T('采集 ')+channelName(x),'source'):ico('channelSessions','right',T('查看会话'),x.id)}</div>`).join('')||empty(T('没有需要处理的渠道'))}</div></section>`;
}
function health(d){
 const t=d.totals;
 return `<div class="stack"><div class="card">${summary([[T('已发现渠道'),fmt(t.sources)],[T('独立会话'),fmt(t.sessions)],[T('已索引用量'),fmt(t.requests)],[T('异常文件 / 行'),fmt(t.errors)+' / '+fmt(t.bad)]])}</div>
 <div class="ts-wide"><span class="row">${icon('health')}${status()}</span><small>${T('本地索引')} ${fmt(d.bytes/1048576)} MB</small></div>
 ${progress.busy?track(100*progress.done/Math.max(1,progress.total)):''}
 ${d.issues.length?section(T('读取问题'),d.issues.map(x=>row(esc(sourceName(x.source)),esc(x.error||x.bad+T(' 行无法解析')),x.sid?button('jump',T('查看'),'right','',x.sid):'')).join('')):''}
 <div class="ts-halves">${section(T('统计口径'),row(T('上下文估算'),T('Qoder 等来源缺少可核实的 Token 数，默认从总量中排除。'),fmt(t.estimates||0))+row(T('缺少单价'),T('保留 Token 统计，费用留空。'),fmt(t.unpriced||0)))}
 ${section(T('价格覆盖'),`<div class="ts-scroll" style="max-height:170px">${d.missing.map(x=>`<div class="pair data-line"><span>${esc(x.model)}</span><b>${fmt(x.requests)} ${T('次',x.requests)}</b></div>`).join('')||T('模型均有本地单价')}</div>`)}</div>
 ${channels(false)}<div class="ts-wide"><small>${T('重新核对所有本地文件和归档，期间仍可浏览已索引数据。')}</small>${button('rebuild',T('完整重扫'),'reset')}</div></div>`;
}
function example(k){return ({get_usage:{hours:24},get_session:{id:S.sid||''},search_sessions:{limit:5},analyze_cache:{days:1},compare_models:{days:7},open_view:{view:'sessions'}})[k]||{}}
function config(){
 return S.protocol==='mcp'?JSON.stringify({mcpServers:{tokenscope:{command:boot.cli,args:['mcp']}}},null,2):`& '${boot.cli.replaceAll("'","''")}' usage --hours 24 --json`;
}
function settings(){
 let content='';
 const setting=(k,title,txt)=>row(title,txt,toggle(k,boot[k],title));
 if(S.settings==='general')content=section(T('常规'),row(T('界面语言'),'',segment('language',[['zh-CN','简体中文'],['en','English']],boot.language))+
 row(T('显示主题'),T('仅影响 TokenScope 窗口。'),segment('setTheme',[['light',T('浅色')],['dark',T('深色')]],boot.theme))+setting('startup',T('登录 Windows 时静默启动'),T('启动后只显示托盘图标。关闭主窗口会释放网页视图。'))+
 row(T('运行方式'),'Windows x64 · 0.4.0',button('page',T('数据健康'),'health','','health')));
 if(S.settings==='channels')content=channels(true);
 if(S.settings==='capture')content=section(T('自动采集'),setting('auto',T('后台更新用量'),T('Windows 文件变化后合并更新，每 90 秒复查渠道和归档。'))+setting('wsl',T('采集运行中的 WSL'),T('仅检查正在运行的发行版，离线时保留历史数据。'))+row(T('最近检查'),status(),button('sync',T('立即同步'),'reset')))+
 section(T('去重与归档'),`<p class="ts-helper">${T('原文件以只读方式打开，排除已识别的桥接目录与 WSL 镜像。普通日志从上次读取位置继续，压缩日志仅在变化时重读。暂停采集不会删除历史。')}</p>`);
 if(S.settings==='privacy')content=section(T('数据与隐私'),setting('content',T('在会话详情中查看正文'),T('仅在打开正文页时读取对应日志。正文不入库，不经本地 AI 接口返回。部分来源只提供用量。'))+
 row(T('本地数据目录'),`<span class="ts-path">${esc(boot.root)}</span>`,ico('copyRoot','copy',T('复制数据目录')))+
 row(T('索引内容'),T('保存会话 ID、项目名、文件位置、时间、模型和用量。已有 Codex 标题仅用于桌面检索。'),'')+
 row(T('本地价格表'),T('prices.json 是独立的单价快照，按每百万 Token 的美元单价估算。修改后重启并完整重扫。'),''));
 if(S.settings==='ai')content=section(T('本地 AI'),setting('ai',T('允许本地工具读取统计'),T('仅当前 Windows 用户可通过本机命名管道访问。包含项目名和会话 ID，不提供标题、正文或文件路径。'))+
 (boot.ai?setting('control',T('允许同步和打开窗口'),T('控制权限对当前账户下的本地调用方生效，不允许改设置、运行命令或写入源日志。')):''))+
 section(T('接入方式'),`<pre class="ts-out">${esc(config())}</pre><div class="ts-wide"><small>${S.protocol==='mcp'?T('标准输入输出传输。将配置加入所用客户端即可。'):T('在 PowerShell 中运行示例。')}</small>${button('copyConfig',T('复制'),'copy')}</div>`,segment('protocol',[['mcp','MCP'],['cli','CLI']],S.protocol))+
 section(T('工具调试'),`<div class="ts-wide">${options('tool',Object.entries(toolLabels).map(([k,v])=>[k,v+' · '+k]),S.tool,'','ts-select')}</div>
 <div class="ts-caption">${Object.keys(boot.tools.find(t=>t.name===S.tool)?.inputSchema.properties||{}).join(' · ')||T('此工具无需参数')}</div>
 <textarea class="ts-arg" spellcheck="false" name="arg" aria-label="${T('JSON 参数')}">${esc(S.arg)}</textarea><div class="ts-wide">${link('example',T('恢复示例'),'reset')}${button('run',T('运行工具'),'play','primary')}</div>
 ${S.output?`<pre class="ts-out" id="response">${esc(S.output)}</pre>`:''}`);
 return `<div class="ts-panels"><nav class="ts-menu">${Object.entries(sections).map(([k,[label,sym]])=>`<button class="nav ${k===S.settings?'on':''}" ${actions('settings',k)}>${icon(sym)}${label}</button>`).join('')}</nav><div class="stack">${content}</div></div>`;
}

function draw(){
 const views={overview,analysis,experiments,live:liveView,sessions:library,health,settings};
 choices.clear();statKeys=[];
 const body=views[S.page](payload);
 const changed=renderedPage!==S.page;
 document.documentElement.dataset.theme=boot.theme;
 updateMarkup($('#shell'),side()+`<main><div class="content">${top()}<div id="page">${body}</div></div></main>`);
 renderedPage=S.page;
 document.body.dataset.page=S.page;
 document.title=NAV[S.page]+' · TokenScope';
 positionMarkers();
 decorateHints($('#shell'));
 if(changed){$('#shell').scrollTop=0;hidePopup(false);reveal($('#page'),6,220,.35)}
}
async function refresh(reload=false){
 const ticket=++epoch;
 if(reload||!boot){
    let b=await call('boot');if(ticket!==epoch)return;
    boot=b;progress=b.progress;lastRun=progress.finished;
    if(english!==(b.language==='en')){
      english=b.language==='en';
      document.documentElement.lang=b.language;
      clearHint();hidePopup(false);renderBar();refreshLabels();usageLabels();
      clearTimeout(toastTimer);$('#toast').classList.remove('show');
    }
 }
 let data,info=null;
 if(over()){
    const {channel,model,project,estimated,...range}=filter();
    const filters={channel,model,project,estimated};
    data=await call('get_usage',{...filters,...range});
    data.filters=filters;
    if(ticket!==epoch)return;
    if(!S.project&&!S.model&&data.projects.length)scope=data.projects;
 }else if(S.page==='sessions'){
    data=await call('search_sessions',{query:S.q,offset:S.offset,limit:40,channel:S.channel,project:S.project,model:S.model,starred:S.lib==='star',...S.recent?.args});
    if(ticket!==epoch)return;
    if(!data.items.some(i=>i.id===S.sid))S.sid=data.items[0]?.id||'';
    if(S.sid){
       info=await call('get_session',{id:S.sid,offset:S.detailOffset,limit:40,...S.recent?.args});
       if(S.tab==='content'&&boot.content){
        try{info.text=await call('messages',{id:S.sid})}
        catch(e){info.text={messages:[],notice:e.message}}
       }
    }
 }else if(S.page==='live')data=await call('recent',{channel:S.channel,project:S.project});
 else if(S.page==='health')data=await call('diagnose');
 if(ticket!==epoch)return;
 if(over()&&!scope.length&&!S.project)scope=data.projects;
 session=info;payload=data;
 draw();
}
function resetLib(keepScope=false){
 if(!keepScope)S.recent=null;
 S.sid='';S.offset=0;S.detailOffset=0;S.tab=S.recent?'requests':'overview';
}
function clearScope(){S.project='';S.model='';S.channel='';S.lib='all';S.q='';resetLib()}
async function navigate(page,id=''){
 if(!Object.hasOwn(NAV,page))return;
 if(page!=='sessions'&&S.recent){resetLib();S.q='';S.lib='all'}
 if(page==='sessions'&&id){clearScope();S.q=id;S.sid=id}
 if(page==='overview'&&!['tokens','requests','sessions','usd','hit'].includes(S.sortBy)){S.sortBy=S.metric;S.descending=true}
 if(page==='settings'||page==='health')S.health='all';
 S.page=page;await refresh(page==='health'||page==='settings');
}
async function setPref(key,value){
 await call('set',{key,value});
 await refresh(true);
}
async function act(k,id){
 switch(k){
 case 'retry':return refresh(true);
 case 'home':clearScope();S.expanded='';S.period='today';return navigate('overview');
 case 'page':if(id==='sessions'){resetLib();S.model='';S.q='';S.lib='all'}return navigate(id);
 case 'settings':S.settings=id;return navigate('settings');
 case 'theme':return setPref('theme',boot.theme==='dark'?'light':'dark');
 case 'language':if(!sheet&&id!==boot?.language)return setPref('language',id);return;
 case 'setTheme':return setPref('theme',id);
 case 'toggle':if(id==='estimated'){S.estimated=!S.estimated;return refresh()}return setPref(id,!boot[id]);
 case 'source':await call('source',{id,enabled:!boot.sources.find(x=>x.id===id).enabled});return refresh(true);
 case 'sync':case 'rebuild':{
    if(k==='rebuild'&&id!=='confirmed')return askRebuild();
    const reply=await call(k==='sync'?'sync_now':'rebuild');
    toast(reply.started?T('正在检查本地会话'):T('已有同步任务正在运行'));return refresh(true);
 }
 case 'healthTab':S.health=id;break;
 case 'export':return showExport();
 case 'dateRange':return calendar();
 case 'clearQuery':S.q='';resetLib(true);await refresh();$('[name=q]')?.focus();return;
 case 'pause':S.live=!S.live;return refresh();
 case 'compare':S.compare=!S.compare;break;
 case 'metric':S.metric=id;S.sortBy=id;S.descending=true;break;
 case 'period':if(id==='calendar')return calendar();S.period=id;return refresh();
 case 'group':case 'rankGroup':
    if(S.group!==id)S.expanded='';
    S.group=id;
    if(k==='group'&&S.page!=='analysis')return navigate('analysis');
    break;
 case 'labGroup':S.labGroup=id;S.labA=S.labB='';break;
 case 'project':S.project=S.project===id?'':id;resetLib();if(!over()&&!['sessions','live'].includes(S.page))return navigate('overview');return refresh();
 case 'drill':return usageDrill(id);
 case 'returnUsage':{
    const {origin,scroll}=S.recent;
    resetLib();S.q='';S.lib='all';await navigate(origin);$('#shell').scrollTop=scroll;return;
 }
 case 'clearFilters':clearScope();S.expanded='';return refresh();
 case 'mixGroup':S.mixGroup=id;break;
 case 'mixFilter':{
    const key=fields[S.mixGroup];
    S[key]=S[key]===id?'':id;
    S.group=opposite[S.mixGroup]||'projects';S.expanded='';return refresh();
 }
 case 'expandStat':S.expanded=S.expanded===id?'':id;break;
 case 'sortStat':S.descending=S.sortBy===id?!S.descending:true;S.sortBy=id;break;
 case 'channelSessions':clearScope();S.channel=id;return navigate('sessions');
 case 'session':case 'jump':return navigate('sessions',id);
 case 'libPage':S.offset+=40*Number(id);S.sid='';S.tab=S.recent?'requests':'overview';S.detailOffset=0;await refresh();if($('.inbox'))$('.inbox').scrollTop=0;return;
 case 'reqPage':S.detailOffset+=40*Number(id);await refresh();if($('.session-pane'))$('.session-pane').scrollTop=0;return;
 case 'pick':S.sid=id;S.detailOffset=0;S.tab=S.recent?'requests':'overview';await refresh();if($('.session-pane')){$('.session-pane').scrollTop=0;reveal($('.session-pane'),3)}return;
 case 'star':await call('star',{id});return refresh();
 case 'libType':resetLib(true);S.lib=id;return refresh();
 case 'detailTab':S.tab=id;S.detailOffset=0;await refresh();reveal($('.ts-sess'),3);return;
 case 'protocol':S.protocol=id;break;
 case 'example':S.arg=JSON.stringify(example(S.tool),null,2);S.output='';break;
 case 'run':{
   try{
     const input=JSON.parse(S.arg);const reply=await call('try',{name:S.tool,input});
     S.output=JSON.stringify(reply,null,2);
   }catch(e){S.output=T('调用失败，')+e.message}
   draw();$('#response')?.scrollIntoView({behavior:'smooth',block:'nearest'});return;
 }
 case 'copyId':case 'copyConfig':case 'copyRoot':
    await call('copy',{value:k==='copyRoot'?boot.root:k==='copyId'?id:config()});toast(T('已复制'));return;
 default:return;
 }
 draw();
 if(k==='rankGroup'||k==='group'||k==='sortStat')reveal($('.rank-table tbody'),3);
 if(k==='mixGroup'||k==='metric'){reveal($('.ts-donut'),0,215);reveal($('.ts-mix'),3,210)}
 if(k==='expandStat'&&S.expanded)for(const tr of $$('.rank-sub'))reveal(tr,3);
}
document.addEventListener('click',e=>{
 let el=e.target.closest('[data-act]');
 if(el&&!el.disabled)act(el.dataset.act,el.dataset.id||'').catch(fail);
});
document.addEventListener('keydown',e=>{
 if(e.key==='Enter'&&e.target.matches('tr[data-act]'))e.target.click();
 if(e.ctrlKey&&e.key.toLowerCase()==='f'){e.preventDefault();searchFocus().catch(fail)}
});
let debounce;
document.addEventListener('input',e=>{
 if(e.target.name==='arg')S.arg=e.target.value;
 if(e.target.name==='q'&&!e.isComposing){
   S.q=e.target.value;resetLib(true);clearTimeout(debounce);
   debounce=setTimeout(()=>refresh().catch(fail),160);
 }
});
function selectValue(k,v){
 if(k==='channel'||k==='model'){
   S[k]=v;S.expanded='';
   if(v&&over())S.group=k==='channel'?'models':'channels';
   resetLib();refresh().catch(fail);
 }
 if(k==='labA'||k==='labB'){S[k]=v;draw()}
 if(k==='tool'){S.tool=v;S.output='';S.arg=JSON.stringify(example(v),null,2);draw()}
}
document.addEventListener('pointermove',e=>{
 const tip=$('.ts-tooltip');if(!tip)return;
 const i=e.target.dataset.bin;
 if(i==null){tip.hidden=true;return}
 const p=chartData[i];
 tip.innerHTML=`<b>${p.range||p.label}</b>${p.future?T('尚未发生'):value(S.metric,p.y)}${S.compare?`<small>${T('上期')} ${value(S.metric,p.previous)}</small>`:''}`;
 tip.hidden=false;
 const box=$('.ts-graph').getBoundingClientRect();
 tip.style.left=Math.min(box.width-tip.offsetWidth-4,Math.max(4,e.clientX-box.left+12))+'px';
});
window.addEventListener('resize',positionMarkers);
chrome.webview.addEventListener('message',e=>{
 const m=e.data;
 if(m.frame){setWindowState(m);return}
 if(m.page){dismissSheet(false);hidePopup(false);navigate(m.page,m.id).catch(fail);return}
 const c=calls.get(m.id);if(!c)return;
 calls.delete(m.id);clearTimeout(c.timer);
 if(m.ok)c.resolve(m.data);else c.reject(new Error(m.error));
});
let tick=0;
setInterval(async()=>{
 if(!boot||document.hidden||!renderedPage||sheet||popup)return;
 try{
    progress=await call('progress');
    if($('#syncState'))$('#syncState').textContent=status();
    if(!progress.busy&&progress.finished!==lastRun){
      if(S.page==='settings'&&S.settings==='ai')return;
      if(S.page==='live'&&!S.live)return;
      if(S.page==='sessions'&&S.tab==='content')return;
      await refresh(true);
    }else if(over()&&S.period==='24h'&&payload?.hours&&Date.now()-payload.end>=60000&&calls.size===0)await refresh();
    else if(S.page==='health'&&progress.busy&&renderedPage===S.page)draw();
    else if(++tick%5===0&&S.page==='live'&&S.live)await refresh();
 }catch(e){toast(e.message)}
},2000);
window.tsReady=true;
