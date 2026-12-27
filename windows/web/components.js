function fillUI(html,values) {
  return html.replace(/__([A-Z]+)__/g,(_,key)=>values[key]??'');
}
const icon = (key,sz) => {
  const size=sz?`style="width:${sz}px;height:${sz}px"`:'';
  if(outlines[key])return `<svg class="ic" ${size} viewBox="0 0 24 24" aria-hidden="true"><path d="${outlines[key]}"/></svg>`;
  if(key==='rise'||key==='fall')return `<span class="direction ${key}" aria-hidden="true">${icon('asc',14)}</span>`;
  return glyphs[key].replace('__SIZE__',size);
};
const logo = `<svg class="logo" viewBox="0 0 36 36" aria-hidden="true"><rect width="36" height="36" rx="9" fill="var(--ink)"/><g stroke="var(--surface)" stroke-width="4.9" stroke-linecap="round" transform="skewX(-12) translate(4)"><path d="M9 24V16"/><path d="M18 27V9"/><path d="M27 21V13"/></g></svg>`;
const actions = (name,id='')=>`data-act="${name}" data-id="${esc(id)}"`;
const ico = (name,sym,title,id='') => `<button class="ico" ${actions(name,id)} aria-label="${esc(title)}" title="${esc(title)}">${icon(sym)}</button>`;
const button = (a,label,sym='',cl='',id='')=>`<button class="btn ${cl}" ${actions(a,id)}>${sym?icon(sym):''}${label}</button>`;
const link = (a,label,sym='',id='') => `<button class="link" ${actions(a,id)}>${label}${sym?icon(sym):''}</button>`;
const dot = color=>`<i class="dot" style="--dot:${color}"></i>`;
const track = (pct,c='var(--tone1)')=>`<span class="track" aria-hidden="true" style="--bar:${c}">${fillUI(eui.progress,{PCT:+Math.min(100,Math.max(0,pct)).toFixed(3)})}</span>`;
function segment(act,items,value,cl=''){
  const legend={columns:T('统计列'),labGroup:T('比较维度'),chartMode:T('图表类型'),language:T('界面语言'),mixGroup:T('用量分布'),rankGroup:T('用量排行'),group:T('分析维度'),period:T('时间范围'),metric:T('趋势指标'),liveSpan:T('回放范围'),setTheme:T('显示主题'),currency:T('显示货币'),libRange:T('会话时间'),libType:T('会话集合'),detailTab:T('会话详情'),protocol:T('交互方式'),aiTab:T('执行结果'),healthTab:T('数据健康视图'),channelEnv:T('环境')}[act];
  const children=items.map(([k,v,t])=>fillUI(value===k?eui.current:eui.other,{
    ACT:act,ID:esc(k),ITEM:v,A11Y:t?`aria-label="${esc(t)}" title="${esc(t)}"`:''
  })).join('');
  return fillUI(eui.group,{LEGEND:legend,GROUP:cl,CHILDREN:children});
}
const outlines={
  console:'M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Zm3 5 3 3-3 3m6 0h4',
  sessions:'M6 5h13a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-7l-5 4v-4H6a3 3 0 0 1-3-3V8a3 3 0 0 1 3-3ZM8 9h8m-8 4h5',
  health:'M2 12h5l3-8 4 16 3-8h5M4 7V5a2 2 0 0 1 2-2h1m10 0h1a2 2 0 0 1 2 2v2M4 17v2a2 2 0 0 0 2 2h1m10 0h1a2 2 0 0 0 2-2v-2',
  search:'M20.5 20.5 16 16M18 10.5a7.5 7.5 0 1 1-15 0 7.5 7.5 0 1 1 15 0Z',
  star:'m12 3 2.8 5.8 6.4.9-4.6 4.5 1.1 6.4-5.7-3-5.7 3 1.1-6.4-4.6-4.5 6.4-.9Z',
  upload:'M12 16V3m-5 5 5-5 5 5M4 15v4a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-4',
  copy:'M9 8h10a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H9a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2ZM3 15V5a2 2 0 0 1 2-2h10',
  sliders:'M3 6h5m4 0h9M3 18h10m4 0h4M10 4a2 2 0 1 0 0 4 2 2 0 1 0 0-4Zm5 12a2 2 0 1 0 0 4 2 2 0 1 0 0-4Z',
  branch:'M6 3v12a4 4 0 0 0 4 4h6m1-3a3 3 0 1 0 0 6 3 3 0 1 0 0-6ZM6 6a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z',
  alert:'M12 7v6m0 3v.2M21.5 12a9.5 9.5 0 1 1-19 0 9.5 9.5 0 0 1 19 0Z',
  shield:'M12 2 3 6v5c0 5 5 9 9 11 4-2 9-6 9-11V6ZM8 12l3 3 5-6'
};
