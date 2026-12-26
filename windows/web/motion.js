const reducedMotion=matchMedia('(prefers-reduced-motion: reduce)');
const markerGroups='.seg,.navset,.project-list,.kpis,.bottomnav';
const entrances=new WeakMap();
let renderedPage=null;
function reveal(el,distance=0,duration=180,opacity=.55){
  if(!el||reducedMotion.matches||!el.animate)return;
  entrances.get(el)?.cancel();
  entrances.set(el,el.animate([{opacity,transform:`translateY(${distance}px)`},{opacity:1,transform:'none'}],
    {id:'reveal',duration,easing:'cubic-bezier(.2,.75,.24,1)'}));
}
function positionMarkers(){
  // Measure before writing. offset* ignores button press transforms and page entry motion.
  const markers=$$(markerGroups).map(group=>{
    const active=$(':scope > button.on,:scope > .kpi[aria-pressed=true]',group);
    if(!active||!active.offsetWidth)return {group};
    let x=active.offsetLeft,y=active.offsetTop,w=active.offsetWidth,h=active.offsetHeight;
    if(group.matches('.kpis')){y+=h-1;h=2}
    if(group.matches('.bottomnav')){x+=w*.2;y-=6;w*=.6;h=2}
    return {group,x,y,w,h};
  });
  for(const {group,x,y,w,h} of markers){
    const style=group.style;
    if(!w){
      if(group.dataset.marker)group.dataset.marker='off';
      continue;
    }
    style.setProperty('--mark-x',x+'px');style.setProperty('--mark-y',y+'px');
    style.setProperty('--mark-w',w+'px');style.setProperty('--mark-h',h+'px');
    group.dataset.marker='on';
  }
}
function nodeKey(node){
  if(node.nodeType!==1)return node.nodeName;
  return node.localName+'|'+(node.id||node.dataset.series||node.getAttribute('name')||
    (node.hasAttribute('data-act')?node.dataset.act+':'+(node.dataset.id??''):''));
}
function patchChildren(parent,next){
  let cursor=parent.firstChild;
  for(const fresh of [...next.childNodes]){
    const key=nodeKey(fresh);
    let node=cursor;
    while(node&&nodeKey(node)!==key)node=node.nextSibling;
    if(!node){parent.insertBefore(fresh,cursor);continue}
    if(node!==cursor)parent.insertBefore(node,cursor);
    cursor=node.nextSibling;
    if(node.isEqualNode(fresh))continue;
    if(node.nodeType!==1){node.nodeValue=fresh.nodeValue;continue}
    for(const name of node.getAttributeNames()){
      if(name==='data-marker'||(name==='style'&&node.dataset.marker))continue;
      if(!fresh.hasAttribute(name))node.removeAttribute(name);
    }
    for(const {name,value} of fresh.attributes){
      if(node.getAttribute(name)!==value)node.setAttribute(name,value);
    }
    if(node.id==='chart')continue; // SVG and probe are updated separately.
    if(node.id==='page'&&renderedPage!==S.page){
      node.replaceChildren(...fresh.childNodes);continue;
    }
    patchChildren(node,fresh);
    if(node.localName==='select')node.selectedIndex=$$('option',node).findIndex(o=>o.defaultSelected);
    if(node.localName==='textarea'&&node.value!==node.defaultValue)node.value=node.defaultValue;
    if(node.localName==='input'){
      if(node.type==='checkbox')node.checked=node.defaultChecked;
      else if(node.value!==node.defaultValue)node.value=node.defaultValue;
    }
    if(S.page!=='live'&&node.matches('.euiStat__title,.summary strong,.center strong'))reveal(node,3);
  }
  while(cursor){const nextNode=cursor.nextSibling;cursor.remove();cursor=nextNode}
}
function updateMarkup(parent,html){
  const template=document.createElement('template');
  template.innerHTML=html;
  patchChildren(parent,template.content);
}
