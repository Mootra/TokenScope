const choices=new Map();
let popup=null,sheet=null,windowMax=false,hintTimer;
const bar=$('#chromeBar');
const popRoot=$('#menuRoot'), sheetRoot=$('#dialogRoot');
const tip=document.createElement('div');
tip.id='appHint';tip.hidden=true;tip.setAttribute('role','tooltip');document.body.append(tip);
function decorateHints(el){
  for(const node of $$('[title]',el)){
    node.dataset.hint=node.getAttribute('title');
    node.removeAttribute('title');
  }
}
const pen=(path,size=18)=>`<svg width="${size}" height="${size}" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${path}"/></svg>`;
const frameIcons={
 minimize:pen('M4 10h12'),maximize:pen('M5.5 4h9A1.5 1.5 0 0116 5.5v9a1.5 1.5 0 01-1.5 1.5h-9A1.5 1.5 0 014 14.5v-9A1.5 1.5 0 015.5 4Z'),
 restore:pen('M7 6V4a1 1 0 011-1h8a1 1 0 011 1v8a1 1 0 01-1 1h-2M4 7h8a1 1 0 011 1v8a1 1 0 01-1 1H4a1 1 0 01-1-1V8a1 1 0 011-1Z'),
 close:pen('M4.5 4.5l11 11m0-11-11 11'),
 more:pen('M4 10h.1M10 10h.1M16 10h.1').replace('stroke-width="1.5"','stroke-width="3"')
};
function cap(action,text){return `<button data-frame="${action}" aria-label="${text}" data-hint="${text}">${frameIcons[action]}</button>`}
function renderBar(){
  bar.innerHTML=`<div class="wordmark"><button aria-label="${T('TokenScope 首页')}" data-act="home">${logo}<span>TokenScope</span></button></div>
  <button id="findAll" aria-label="${T('搜索会话')}"><span>${icon('search',15)} ${T('搜索会话')}</span><kbd>Ctrl F</kbd></button>
  <div id="frameButtons"><button class="language-btn" aria-label="${english?'简体中文':'English'}" data-hint="${english?'简体中文':'English'}" ${actions('language',english?'zh-CN':'en')}>${english?'中文':'EN'}</button>${cap('more',T('窗口菜单'))}<i></i>${cap('minimize',T('最小化'))}${cap('maximize',T('最大化'))}${cap('close',T('关闭到托盘'))}</div>`;
  setWindowState({maximized:windowMax});
}
renderBar();
function setWindowState(m){
  windowMax=m.maximized;
  const el=$('[data-frame=maximize]');
  el.innerHTML=windowMax?frameIcons.restore:frameIcons.maximize;
  el.setAttribute('aria-label',el.dataset.hint=windowMax?T('还原'):T('最大化'));
  if(m.menu)showWindowMenu();
}
async function searchFocus(){
  if(S.page!=='sessions'){clearScope();await navigate('sessions')}
  const input=$('[name=q]');input?.focus();input?.select();
}
function clearHint(){clearTimeout(hintTimer);tip.hidden=true}
document.addEventListener('pointerover',e=>{
  clearHint();
  const el=e.target.closest('[data-hint]');
  if(!el || (el.matches('.clip,.shorten,.nav')&&el.scrollWidth<=el.clientWidth&&(!el.matches('.nav')||innerWidth>960)))return;
  hintTimer=setTimeout(()=>{
    if(!el.isConnected||!el.matches(':hover'))return;
    tip.textContent=el.dataset.hint;tip.hidden=false;
    const b=el.getBoundingClientRect();
    tip.style.left=Math.min(innerWidth-tip.offsetWidth-8,Math.max(8,b.x+(b.width-tip.offsetWidth)/2))+'px';
    tip.style.top=(b.bottom+tip.offsetHeight+15<innerHeight?b.bottom+7:b.top-tip.offsetHeight-7)+'px';
  },480)
});
document.addEventListener('pointerout',clearHint);
document.addEventListener('scroll',clearHint,true);
function hidePopup(focus=true){
  if(!popup)return;
  const {anchor}=popup;popup=null;popRoot.replaceChildren();
  anchor?.setAttribute('aria-expanded','false');
  if(focus&&anchor?.isConnected)anchor.focus({preventScroll:true});
}
function floated(anchor,html,extra=''){
  hidePopup(false);clearHint();
  popRoot.innerHTML=`<div class="float-box ${extra}">${html}</div>`;
  const box=popRoot.firstElementChild,rect=anchor.getBoundingClientRect();
  box.style.minWidth=Math.min(360,Math.max(180,rect.width))+'px';
  const x=extra==='frame-menu'?innerWidth-box.offsetWidth-9:rect.x;
  box.style.left=Math.max(7,Math.min(x,innerWidth-box.offsetWidth-8))+'px';
  const top=rect.bottom+6;
  box.style.top=(top+box.offsetHeight<innerHeight-4?top:Math.max(8,rect.y-box.offsetHeight-6))+'px';
  anchor.setAttribute('aria-expanded','true');
  popup={anchor,box};
  return box;
}
function showWindowMenu(){
  if(sheet)return;
  const anchor=$('[data-frame=more]');
  const entries=[['minimize',T('最小化')],['maximize',windowMax?T('还原'):T('最大化')],['close',T('收至托盘')],['exit',T('退出 TokenScope')]];
  const box=floated(anchor,`<div role="menu">${entries.map(([k,v])=>`<button role="menuitem" data-frame="${k}">${k==='exit'?icon('stop',16):k==='maximize'&&windowMax?frameIcons.restore:frameIcons[k]}${v}</button>`).join('')}</div>`,'frame-menu');
  $('button',box).focus({preventScroll:true});
}
function choose(anchor){
  const key=anchor.dataset.select,x=choices.get(key);
  if(!x)return;
  const searchable=x.items.length>7;
  const list=`<div id="choiceList" role="listbox" aria-label="${esc(x.title)}"></div>`;
  const box=floated(anchor,(searchable?`<label class="picker-search">${icon('search',15)}<input spellcheck="false" autocomplete="off" placeholder="${key==='channel'?T('查找渠道'):key==='model'?T('查找模型'):T('搜索选项')}" aria-label="${T('筛选选项')}"></label>`:'')+list,'choices');
  const search=$('input',box);
  function populate(){
    const value=search?.value.trim().toLowerCase()||'';
    const rows=x.items.filter(([k,v])=>(k+' '+v).toLowerCase().includes(value));
    const list=$('#choiceList',box);
    list.innerHTML=rows.map(([k,v])=>`<button id="opt-${x.items.findIndex(e=>e[0]===k)}" data-key="${esc(k)}" role="option" aria-selected="${k===x.value}" tabindex="-1">
      <span>${esc(v)}</span>${k===x.value?icon('check',15):''}</button>`).join('')||`<div class="no-choice">${T('没有匹配项')}</div>`;
    for(const el of $$('button',list))el.onclick=()=>{hidePopup();selectValue(key,el.dataset.key)};
    const active=$('[aria-selected=true]',list)||$('button',list);
    if(active){active.classList.add('current');list.scrollTop=Math.max(0,active.offsetTop-list.offsetTop-90)}
    if(!search)active?.focus({preventScroll:true});
  }
  populate();
  const r=anchor.getBoundingClientRect();
  const lower=innerHeight-r.bottom-10,upper=r.top-10;
  const above=lower<box.offsetHeight && upper>lower;
  $('#choiceList',box).style.maxHeight=Math.max(96,Math.min(310,(above?upper:lower)-(searchable?56:14)))+'px';
  box.style.top=(above?Math.max(6,r.top-box.offsetHeight-6):r.bottom+6)+'px';
  if(search){search.oninput=populate;search.focus({preventScroll:true})}
}
function dismissSheet(focus=true){
  if(!sheet)return;
  const prev=sheet.focus;
  sheet=null;sheetRoot.replaceChildren();
  $('#shell').inert=false;
  if(focus&&prev?.isConnected)prev.focus({preventScroll:true});
}
function dialog(label,html,extra=''){
  hidePopup(false);dismissSheet(false);clearHint();
  const active=document.activeElement;
  sheetRoot.innerHTML=`<div class="ts-shade"><div class="ts-modal ${extra}" tabindex="-1" role="dialog" aria-labelledby="modalLabel" aria-modal="true">
    <div class="pair modal-head"><h2 id="modalLabel">${esc(label)}</h2><button class="ico" data-dismiss aria-label="${T('关闭')}">${icon('close',16)}</button></div>${html}</div></div>`;
  const box=$('.ts-modal',sheetRoot);
  sheet={box,focus:active};$('#shell').inert=true;
  $('.ts-shade').onclick=e=>{if(e.target===e.currentTarget||e.target.closest('[data-dismiss]'))dismissSheet()};
  (box.querySelector('[data-first]')||box).focus({preventScroll:true});return box;
}
const modalFoot=(txt,attr='')=>`<div class="modal-foot"><button class="btn" data-dismiss>${T('取消')}</button><button class="btn primary" data-accept ${attr}>${txt}</button></div>`;
function askRebuild(){
  const box=dialog(T('完整重扫'),`<p class="modal-note">${T('重新读取已启用渠道的会话和压缩归档。期间磁盘使用量会增加，原始文件会保留。')}</p>${modalFoot(T('开始重扫'))}`);
  $('[data-accept]',box).onclick=()=>{dismissSheet();act('rebuild','confirmed').catch(fail)};
}
function folderInfo(id){
  const x=boot.sources.find(e=>e.id===id);
  if(!x)return;
  const box=dialog(channelName(x),`<div class="modal-note">${T('本地路径')}</div><div class="path-info">${esc(x.root)}</div><div class="modal-foot"><button class="btn primary" data-copy-folder>${icon('copy')}${T('复制路径')}</button></div>`);
  $('[data-copy-folder]',box).onclick=async()=>{await call('copy',{value:x.root});dismissSheet();toast(T('路径已复制'))};
}
async function showExport(){
  const filters={...displayedFilter(),hourBuckets:!!payload.hours};
  const places=await call('places');
  const initial=places[T('下载')]||places[T('文档')]||Object.values(places)[0]||'';
  const box=dialog(T('导出用量统计'),`<form id="saveForm" novalidate>
    <label class="field-label" for="fileBase">${T('文件名')}</label>
    <div class="save-field"><input id="fileBase" spellcheck="false" autocomplete="off" data-first maxlength="120" value="TokenScope-${day(0)}"><span>.json</span></div>
    <label class="field-label" for="fileFolder">${T('保存位置')}</label>
    <div class="save-field">${icon('folder',16)}<input id="fileFolder" spellcheck="false" autocomplete="off" value="${esc(initial)}"><button type="button" id="browseFolders" aria-expanded="false" aria-controls="folderTree">${T('浏览')}</button></div>
    <div class="folder-choices">${Object.entries(places).map(([name,path])=>`<button type="button" data-dir="${esc(path)}">${esc(name)}</button>`).join('')}</div>
    <div id="folderTree" hidden></div>
    <div role="status" id="saveInfo">${T('按当前筛选条件导出，不包含会话正文。')}</div>
    <div class="modal-foot"><button class="btn" type="button" data-dismiss>${T('取消')}</button><button type="submit" class="btn primary" data-accept>${icon('download')}${T('保存')}</button></div></form>`,'export-sheet');
  const field=$('#fileFolder',box),name=$('#fileBase',box),hint=$('#saveInfo',box);
  const reflect=()=>$$('[data-dir]',box).forEach(el=>el.setAttribute('aria-pressed',el.dataset.dir===field.value));
  const tree=$('#folderTree',box),browse=$('#browseFolders',box);
  let job=0;
  function expanded(on){
    ++job;tree.hidden=!on;browse.setAttribute('aria-expanded',String(on));browse.textContent=on?T('收起'):T('浏览');
  }
  async function loadFolder(folder){
    expanded(true);const id=job;
    tree.textContent=T('读取中…');
    const info=await call('folders',{folder});
    if(id!==job||!box.isConnected)return;
    if(info.error){tree.textContent=info.error;return}
    field.value=info.path;reflect();
    const prefix=info.path.endsWith('\\')?info.path:info.path+'\\';
    tree.innerHTML=(info.parent?`<button type="button" data-folder="${esc(info.parent)}">${icon('left',14)}${T('上一级')}</button>`:'')+
      info.items.map(item=>`<button type="button" data-folder="${esc(prefix+item)}">${icon('folder',15)}<span class="shorten">${esc(item)}</span></button>`).join('')+
      (info.items.length===0?`<small>${T('没有可浏览的子文件夹')}</small>`:info.limited?`<small>${T('已列出 1,000 项，可直接输入路径。')}</small>`:'');
    tree.scrollTop=0;
  }
  browse.onclick=()=>tree.hidden?loadFolder(field.value):expanded(false);
  tree.onclick=e=>{const btn=e.target.closest('[data-folder]');if(btn)loadFolder(btn.dataset.folder)};
  for(const btn of $$('[data-dir]',box))btn.onclick=()=>{field.value=btn.dataset.dir;reflect();if(!tree.hidden)loadFolder(field.value)};
  field.oninput=()=>{expanded(false);reflect()};reflect();name.select();
  $('#saveForm',box).onsubmit=async e=>{
    e.preventDefault();
    const submit=$('[data-accept]',box);
    if(submit.disabled)return;
    submit.disabled=true;
    try{
      const result=await call('export',{filters,folder:field.value,filename:name.value});
      if(!box.isConnected)return;
      if(result.error){hint.textContent=result.error;hint.classList.add('warn');name.focus();return}
      dismissSheet();toast(T('已保存 ')+result.path.split('\\').at(-1));
    }catch(err){hint.textContent=err.message}finally{submit.disabled=false}
  };
}

function calendar(){
  const box=dialog(T('自定义日期'),`<div id="calPeriod"></div><div id="calendar"></div>${modalFoot(T('应用日期'))}`,'dates-sheet');
  const today=day(0);
  let start=S.from,end=S.to;
  const monthOf=s=>new Date(s+'T12:00:00');
  const first=d=>new Date(d.getFullYear(),d.getMonth(),1,12);
  const move=(d,i)=>new Date(d.getFullYear(),d.getMonth()+i,1,12);
  let month=first(monthOf(end));
  const lastMonth=first(new Date());
  const days=[T('一'),T('二'),T('三'),T('四'),T('五'),T('六'),T('日')];
  function drawMonth(){
    const prev=move(month,-1);
    $('#calPeriod',box).innerHTML=`<span>${start.replaceAll('-',' / ')}</span>${icon('right',14)}<span>${end?end.replaceAll('-',' / '):T('选择结束日期')}</span>`;
    const section=d=>{
      const spacer=(d.getDay()+6)%7;
      const count=new Date(d.getFullYear(),d.getMonth()+1,0).getDate();
      const cells=Array.from({length:count},(_,i)=>{
        const date=dateText(new Date(d.getFullYear(),d.getMonth(),i+1,12));
        return `<button data-day="${date}" aria-label="${date}" aria-pressed="${date===start||date===end}" class="date-cell ${date>start&&date<end?'between':''} ${date===today?'today':''}" ${date>today?'disabled':''}>${i+1}</button>`;
      }).join('');
      const heading=d.toLocaleDateString(english?'en-US':'zh-CN',{year:'numeric',month:'long'});
      return `<div class="calendar-month"><h3>${heading}</h3><div class="cal-grid">${days.map(s=>`<small>${s}</small>`).join('')}${'<span></span>'.repeat(spacer)}${cells}</div></div>`;
    };
    const grid=$('#calendar',box);
    grid.innerHTML=`<button data-month="-1" class="ico" aria-label="${T('上个月')}" ${prev.getFullYear()<=2000?'disabled':''}>${icon('left',15)}</button>${section(prev)}${section(month)}
      <button data-month="1" class="ico" aria-label="${T('下个月')}" ${month>=lastMonth?'disabled':''}>${icon('right',15)}</button>`;
    $('[data-accept]',box).textContent=end?T('应用日期'):T('仅选当天');
  }
  drawMonth();
  $('#calendar',box).onclick=e=>{
    const btn=e.target.closest('button');
    if(!btn||btn.disabled)return;
    if(btn.dataset.month){month=move(month,Number(btn.dataset.month));drawMonth();return}
    const d=btn.dataset.day;
    if(!d)return;
    if(end){start=d;end=''}
    else if(d<start){end=start;start=d}else end=d;
    drawMonth();$(`[data-day="${d}"]`,box)?.focus({preventScroll:true});
  };
  $('[data-accept]',box).onclick=()=>{S.from=start;S.to=end||start;S.period='calendar';dismissSheet();refresh().catch(fail)};
}
document.addEventListener('click',e=>{
  const el=e.target.closest('button');if(!el||el.disabled)return;
  if(el.dataset.frame){
    if(el.dataset.frame==='more'){
      if(popup?.anchor===el)hidePopup();else showWindowMenu();
    }else{
      hidePopup(false);call('frame',{action:el.dataset.frame}).catch(fail);
    }
  }else if(el.dataset.select){
    if(popup?.anchor===el)hidePopup();else choose(el);
  }else if(el.id==='findAll')searchFocus().catch(fail);
  else if(el.dataset.sourceInfo)folderInfo(el.dataset.sourceInfo);
});
document.addEventListener('pointerdown',e=>{
  clearHint();
  if(popup&&!popup.box.contains(e.target)&&!popup.anchor.contains(e.target))hidePopup(false);
},true);
document.addEventListener('keydown',e=>{
  if(e.isComposing)return;
  const stop=()=>{e.preventDefault();e.stopImmediatePropagation()};
  if(e.altKey&&e.code==='Space'){stop();showWindowMenu();return}
  if(e.key==='Escape'&&(popup||sheet)){
    stop();if(popup)hidePopup();else dismissSheet();return;
  }
  if(!popup&&!sheet&&e.target.matches('[data-select]')&&['ArrowDown','ArrowUp'].includes(e.key)){
    stop();choose(e.target);return;
  }
  if(popup){
    const list=$$('button',popup.box);
    if(e.key==='Tab'){hidePopup();return}
    let i=list.findIndex(x=>x.classList.contains('current')||x===document.activeElement);
    if(['ArrowDown','ArrowUp','Home','End'].includes(e.key)&&list.length){
      stop();
      if(e.key==='Home')i=0;else if(e.key==='End')i=list.length-1;
      else i=(i+(e.key==='ArrowDown'?1:-1)+list.length)%list.length;
      list.forEach((x,j)=>x.classList.toggle('current',i===j));
      list[i].scrollIntoView({block:'nearest'});
      if(e.target.tagName!=='INPUT')list[i].focus();
    }else if(e.key==='Enter'&&i>=0){stop();list[i].click()}
    return;
  }
  if(sheet){
    if(e.ctrlKey&&e.key.toLowerCase()==='f'){stop();return}
    if(e.key==='Tab'){
      const controls=$$('input,button:not(:disabled)',sheet.box),first=controls[0],last=controls.at(-1);
      if(e.shiftKey&&(e.target===first||e.target===sheet.box)){stop();last.focus()}
      else if(!e.shiftKey&&e.target===last){stop();first.focus()}
    }
  }
},true);
window.addEventListener('blur',()=>{hidePopup(false);clearHint()});
window.addEventListener('resize',()=>{hidePopup(false);clearHint()});
