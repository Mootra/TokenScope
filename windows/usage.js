// Both views and their session links use the same response and time boundaries.
const dimensions={channels:'渠道',models:'模型',projects:'项目'};
const fields={channels:'channel',models:'model',projects:'project'};
const opposite={channels:'models',models:'channels'};
const groupItems=Object.entries(dimensions);
const statName=(k,x)=>k==='channels'?channelName(x):x.name;
const byField=(rows,field,desc=true)=>[...rows].sort((a,b)=>{
 if(a[field]==null||b[field]==null)return Number(a[field]==null)-Number(b[field]==null);
 return (desc?-1:1)*(a[field]-b[field])||b.tokens-a.tokens;
});
const modelKey=s=>s.replace(/[A-Z]/g,c=>c.toLowerCase());
function scopeBar(){
 const {args:a,origin}=S.recent;
 const label=[when(a.from,true).slice(0,10)+' – '+when(a.to-1,true).slice(0,10),
   a.channel&&sourceName(a.channel),a.model,a.project,a.estimated&&'含估算'].filter(Boolean).join('  ·  ');
 return `<div id="scope">${button('returnUsage','返回'+NAV[origin],'left','small')}<span class="shorten" title="${esc(label)}">${esc(label)}</span></div>`;
}
function usageDrill(id){
 const cut=id.indexOf('|');
 const selected=id.startsWith('@')?statKeys[Number(id.slice(1))]:{[fields[id.slice(0,cut)]]:id.slice(cut+1)};
 if(!selected)return;
 const args={...filter(),from:payload.start,to:payload.end,...selected,usageOnly:true};
 resetLib();S.q='';S.lib='all';S.tab='requests';
 S.recent={args,origin:S.page,scroll:$('#shell').scrollTop};
 return navigate('sessions');
}
function mix(d){
 const k=S.mixGroup,metric=S.metric==='hit'?'cacheRead':S.metric;
 const label={tokens:'Token',requests:'请求',cacheRead:'缓存读取',usd:'预估费用'}[metric];
 const colors=['var(--ink)','var(--tone2)','var(--tone3)','var(--tone4)','var(--prev)'];
 const rows=byField(d[k],metric).filter(x=>x[metric]>0),data=rows.slice(0,4);
 if(rows.length>4)data.push({name:'其他',other:true,[metric]:rows.slice(4).reduce((s,e)=>s+e[metric],0)});
 const total=d.total[metric],head=`<div class="pair section-head"><h2>用量分布</h2>${segment('mixGroup',groupItems,k)}</div>`;
 if(!total||!data.length)return `<section class="card mix">${head}${empty('当前没有可统计的'+label)}</section>`;
 let end=0;
 const ring=data.map((x,i)=>{const start=end;end+=100*x[metric]/total;return `${colors[i]} ${start}% ${end}%`}).join(',');
 const list=data.map((x,i)=>{
   const name=x.other?'其他':statName(k,x),amount=x[metric];
   const action=x.other?actions('group',k):actions('mixFilter',x.name);
   const hint=(x.other?'查看全部'+dimensions[k]:'筛选 '+name)+' · '+(metric==='usd'?cash(amount):fmt(amount));
   return `<button ${action} title="${esc(hint)}">${dot(colors[i])}<span class="shorten">${esc(name)}</span><small>${value(metric,amount)}</small><b>${pct(100*amount/total)}</b></button>`;
 }).join('');
 return `<section class="card mix">${head}<div class="ts-donut" style="background:conic-gradient(${ring})">
 <div class="ts-hole"><strong>${metric==='usd'?'$'+compact(total):compact(total)}</strong><small>${label}</small></div></div><div class="ts-mix">${list}</div></section>`;
}

const statColumns={sessions:'会话数',requests:'请求数',tokens:'Token 总量',input:'普通输入',cacheRead:'缓存读取',cacheWrite:'缓存写入',output:'输出',hit:'命中率',usd:'预估费用'};
let statKeys=[];
function summaryCell(x,field,base){
 const n=x[field],v=value(field,n);
 if(field==='usd'&&x.unpriced)return `<span title="${fmt(x.unpriced)} 次请求缺少单价">${v}${n==null?'':' *'}</span>`;
 const bar=field==='tokens'&&base?`<span class="weight"><i style="width:${Math.min(100,n*100/base)}%"></i></span>`:'';
 return `<span title="${field==='hit'||field==='usd'?v:fmt(n)}">${v}</span>${bar}`;
}
function breakdown(d,short){
 const k=S.group,sub=opposite[k],sort=S.sortBy;
 const rows=byField(d[k],sort,S.descending);
 const cols=short?['sessions','requests','tokens','hit','usd']:Object.keys(statColumns);
 const head=cols.map(col=>{
    const on=col===sort;
    return `<th aria-sort="${on?(S.descending?'descending':'ascending'):'none'}"><button ${actions('sortStat',col)} class="${on?'active':''}">${statColumns[col]}<span>${on&&!S.descending?'↑':'↓'}</span></button></th>`;
 }).join('');
 const render=(x,dim,filters,base,expand=false,parent=false)=>{
   const name=statName(dim,x),id='@'+(statKeys.push(filters)-1);
   const hint=parent?(expand?'收起':'展开')+name+' 的'+dimensions[sub]:name+' · 查看会话';
   const mark=parent?icon('right',14):dim==='projects'?icon('folder',15):'';
   const action=parent?actions('expandStat',x.name)+' aria-expanded="'+expand+'"':actions('drill',id);
   return `<tr class="${dim===k?'rank-main':'rank-sub'}">
    <td><button class="rank-name" ${action} title="${esc(hint)}">${mark}<span class="shorten">${esc(name)}</span></button></td>
    ${cols.map(c=>`<td>${summaryCell(x,c,base)}</td>`).join('')}
    <td><button class="rank-open" ${actions('drill',id)} aria-label="查看${esc(name)}的会话">会话 ${icon('right',13)}</button></td></tr>`;
 };
 const body=(short?rows.slice(0,6):rows).map(x=>{
   const open=!!sub&&S.expanded===x.name,selection={[fields[k]]:x.name};
   const main=render(x,k,selection,d.total.tokens,open,!!sub);
   if(!open)return main;
   const children=d.channelModels.filter(p=>k==='channels'?p.source===x.name:modelKey(p.model)===modelKey(x.name));
   return main+byField(children,sort,S.descending).map(p=>render({...p,name:p.model},sub,{channel:p.source,model:p.model},x.tokens)).join('');
 }).join('');
 if(!rows.length)return empty('当前筛选下没有用量记录');
 return `<div class="ts-table rank-table"><table><thead><tr><th>${dimensions[k]} <span>${fmt(rows.length)}</span></th>${head}<th></th></tr></thead><tbody>${body}</tbody></table></div>`;
}
function overview(d){
 return `<div class="stack dashboard">${kpis(d)}<div class="graphs">${chart(d)}${mix(d)}</div>
 <section class="card table-card rankings"><div class="pair section-head"><div class="row"><h2>用量排行</h2>${segment('rankGroup',groupItems,S.group)}</div>${link('group','查看全部','right',S.group)}</div>
 ${breakdown(d,true)}${note(d.total)}</section></div>`;
}
function analysis(d){
 const tabs=groupItems.map(([key,title])=>[key,'按'+title]);
 return `<div class="stack stats-view"><div class="dashboard">${kpis(d)}</div>
 <div class="ts-wide">${segment('group',tabs,S.group)}
 <div class="row ts-mini">包含上下文估算 ${toggle('estimated',S.estimated,'包含估算')}</div></div>
 <div class="card table-card">${breakdown(d,false)}</div>
 <div class="ts-helper">${S.group==='projects'?'':'点击'+dimensions[S.group]+'名称展开'+dimensions[opposite[S.group]]+'明细。'}会话数按组去重。缓存命中率为缓存读取量占全部输入的比例。${note(d.total)}</div>
 </div>`;
}
