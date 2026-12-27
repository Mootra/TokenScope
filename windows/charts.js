// Each slot keeps its original query bounds so a chart selection can open
// precisely the requests behind it, even while a rolling window advances.
function timeline(d,prior=false){
 const span=d.end-d.start,start=d.start-(prior?span:0),end=start+span;
 const hourly=span<=86400000,monthly=span>86400000*100;
 const index=new Map((prior?d.comparison:d.series).map(row=>[row.bucket,row]));
 const bins=[],now=Date.now();
 let from=start;
 while(from<end&&bins.length<400){
   const t=new Date(from),dayLabel=dateText(t);
   const key=d.hours?bins.length:hourly?pad(t.getHours()):dayLabel.slice(0,monthly?7:10);
   const label=hourly?when(from).slice(-5):monthly?key:key.slice(5).replace('-','/');
   if(d.hours)t.setTime(from+3600000);
   else if(hourly)t.setHours(t.getHours()+1);
   else if(monthly){t.setDate(1);t.setMonth(t.getMonth()+1)}
   else t.setDate(t.getDate()+1);
   const to=Math.min(+t,end);
   const until=dateText(t)===dayLabel?when(to).slice(-5):when(to);
   const range=hourly?when(from)+' – '+until:monthly?key:dayLabel;
   bins.push({from,to,label,range,future:from>now,row:index.get(key)});
   from=to;
 }
 return bins;
}
function amount(bin,key){
 if(!bin||bin.future)return null;
 if(!bin.row)return key==='hit'?null:0;
 return bin.row[key]??null;
}
function spark(points,k){
 const ys=points.map(bin=>amount(bin,k)),top=Math.max(0,...ys);
 if(!top||ys.filter(v=>v!=null).length<2)return '';
 const dx=78/Math.max(1,points.length-1);
 let path='',start=true;
 for(let i=0;i<ys.length;i++){
   if(ys[i]==null){start=true;continue}
   const v=ys[i]/(k==='hit'?100:top);
   path+=(start?'M':'L')+(i*dx+1).toFixed(1)+','+(25-v*22).toFixed(1);
   if(start&&ys[i+1]==null)path+='h.15';
   start=false;
 }
 return `<svg class="spark" aria-hidden="true" viewBox="0 0 80 28"><path d="${path}"/></svg>`;
}
const parts=['input','cacheRead','cacheWrite','output'];
function composition(t){
 if(!t.tokens)return '';
 return `<section class="composition" aria-label="${T('Token 构成')}">
 <div class="component-head"><h2>${T('Token 构成')}</h2><div class="meter" aria-hidden="true">${parts.map(k=>`<i class="part-${k}" style="width:${t[k]*100/t.tokens}%"></i>`).join('')}</div></div>
 <div class="components">${parts.map(k=>`<button ${actions('component',k)} class="part-${k}" aria-pressed="${S.component===k}" title="${statColumns[k]} · ${fmt(t[k])} · ${T('查看趋势')}">
 <i></i><span>${statColumns[k]}</span><strong>${compact(t[k])}</strong><small>${pct(100*t[k]/t.tokens)}</small></button>`).join('')}</div>
 </section>`;
}
const chartKey=()=>S.metric==='tokens'&&S.component||S.metric;
function chart(d){
 const k=chartKey(),prev=timeline(d,true);
 chartData=timeline(d).map((p,i)=>({...p,y:amount(p,k),previous:amount(prev[i],k)}));
 const peak=chartData.reduce((best,p,i)=>p.y>0&&(best<0||p.y>chartData[best].y)?i:best,-1);
 const p=chartData[peak];
 const peakButton=p?`<button class="peak" ${actions('timeBin',peak)} title="${p.range} · ${T('查看会话')}">${T('峰值')} <b>${p.label} · ${value(k,p.y)}</b>${icon('right',13)}</button>`:'';
 const title=statColumns[k]||METRICS[k];
 return `<section class="card trend">
 <div class="pair section-head"><h2>${T('用量趋势')}<span>${title}</span></h2>${segment('chartMode',[['line',T('折线')],['bars',T('柱状')]],S.chartMode)}</div>
 <div class="row legendrow"><span class="row"><i class="keyline"></i>${d.hours?T('当前 24 小时'):T('当前时段')}</span><button class="row ${S.compare?'':'off'}" aria-pressed="${S.compare}" data-act="compare"><i class="keyline dashed"></i>${d.hours?T('前 24 小时'):T('上一时段')}</button>${peakButton}</div>
 <div class="ts-graph" tabindex="0" role="slider" aria-label="${T('按时段查看用量')} · ${title}" aria-description="${T('方向键切换时段，回车查看会话')}" aria-valuemin="0" aria-valuemax="${Math.max(0,chartData.length-1)}">
 <svg id="chart" aria-hidden="true"></svg><div class="ts-tooltip" hidden></div></div></section>`;
}
function openBin(i){
 const p=chartData[i];
 if(!p||p.future||!p.row?.requests||renderedPage!=='overview')return;
 return drillScope({from:p.from,to:p.to},p.range);
}
function axisCeiling(high,k){
 if(k==='hit')return 100;
 if(!high)return k==='usd'?1:4;
 const step=high/4,scale=10**Math.floor(Math.log10(step));
 const unit=[1,1.25,1.5,2,2.5,3,4,5,6,8,10].find(v=>v*scale>=step)||10;
 return 4*(k==='usd'?unit*scale:Math.ceil(unit*scale));
}
function tickValue(v,k){
 if(k==='hit')return v+'%';
 if(k==='usd'&&v>0&&v<1)return '$'+Number(v.toPrecision(3));
 return (k==='usd'?'$':'')+compact(+v.toPrecision(7));
}
function plotLine(data,key,x,y,css,base){
 let html='',run=[];
 function finish(){
   if(!run.length)return;
   const pts=run.map(i=>x(i)+','+y(data[i][key])).join(' ');
   if(run.length>1){
     if(base!=null)html+=`<polygon fill="url(#area)" points="${x(run[0])},${base} ${pts} ${x(run.at(-1))},${base}"/>`;
     html+=`<polyline class="${css}" points="${pts}"/>`;
   }
   if(run.length===1||base!=null){
     const last=run.at(-1);
     html+=`<circle cx="${x(last)}" cy="${y(data[last][key])}" r="3.2" fill="${base==null?'var(--axis)':'var(--ink)'}"/>`;
   }
   run=[];
 }
 data.forEach((p,i)=>p[key]==null?finish():run.push(i));finish();
 return html;
}

// Draw directly in the current viewport's CSS pixels. A stretched fixed
// viewBox would scale the labels, circles and stroke widths along with the line.
let observedPlot=null,selectedBin=-1,markerTimer;
const plotObserver=new ResizeObserver(()=>paintPlot());
function syncPlot(){
 const plot=$('.ts-graph');
 if(observedPlot!==plot){
   plotObserver.disconnect();observedPlot=plot;selectedBin=-1;
   if(plot)plotObserver.observe(plot);
 }
 if(plot)paintPlot();
}
function paintPlot(){
 const el=observedPlot,svg=el&&$('#chart',el);
 if(!svg||!chartData.length)return;
 const w=el.clientWidth,h=el.clientHeight;
 if(w<130||h<75)return;
 const key=chartKey(),n=chartData.length,columns=S.chartMode==='bars';
 const high=Math.max(0,...chartData.map(p=>Math.max(p.y||0,S.compare?p.previous||0:0)));
 const max=axisCeiling(high,key),ticks=Array.from({length:5},(_,i)=>tickValue(i*max/4,key));
 const left=Math.max(41,...ticks.map(t=>t.length*7.6+12)),right=w-5,top=14,bottom=h-30;
 const band=(right-left)/n,bw=Math.min(42,band*.69);
 const x=i=>+(left+band*(i+.5)).toFixed(2);
 const y=v=>+(bottom-v/max*(bottom-top)).toFixed(2);
 const step=Math.max(1,Math.ceil((chartData[0].label.length>5?79:60)/band));
 const axis=ticks.map((t,i)=>`<line class="ts-grid" x1="${left}" x2="${right}" y1="${y(i*max/4)}" y2="${y(i*max/4)}"/><text class="ts-axis" text-anchor="end" x="${left-9}" y="${y(i*max/4)+4}">${t}</text>`).join('');
 const labels=chartData.map((p,i)=>{
   if(i%step!==0)return '';
   const half=p.label.length*3.7;
   return `<text x="${Math.min(w-half,x(i))}" y="${h-6}" class="ts-axis" text-anchor="middle">${p.label}</text>`;
 }).join('');
 const marks=columns?chartData.map((p,i)=>p.y>0?`<rect class="column" rx="${Math.min(bw/4,3)}" x="${x(i)-bw/2}" width="${bw}" height="${Math.max(1,bottom-y(p.y))}" y="${y(p.y)}"/>`:'').join(''):plotLine(chartData,'y',x,y,'current-line',bottom);
 const comparison=S.compare?plotLine(chartData,'previous',x,y,'previous-line'): '';
 const bins=chartData.map((p,i)=>`<rect data-bin="${i}" ${p.row?.requests&&!p.future?'data-act="timeBin" data-id="'+i+'"':''} x="${left+i*band}" width="${band}" height="${bottom+5}" fill="transparent"/>`).join('');
 svg.innerHTML=`<defs><linearGradient id="area" x1="0" x2="0" y1="0" y2="1"><stop stop-color="var(--ink)" stop-opacity=".13"/><stop stop-color="var(--ink)" offset="1" stop-opacity=".01"/></linearGradient></defs>${axis}${labels}${marks}${comparison}${bins}`;
 const i=selectedBin<0?Math.max(0,chartData.findLastIndex(p=>!p.future)):Math.min(n-1,selectedBin);
 showBin(el,i,el===document.activeElement);
}
function showBin(el,i,show=true){
 const tip=$('.ts-tooltip',el),p=chartData[i];
 if(!p)return;
 selectedBin=i;
 const k=chartKey();
 const current=p.future?T('尚未发生'):!p.row?.requests?T('此时段无请求'):p.y==null&&k==='usd'?T('缺少单价'):value(k,p.y);
 el.setAttribute('aria-valuenow',i);
 el.setAttribute('aria-valuetext',p.range+' · '+current);
 hideBin(el);
 if(!show)return;
 const rect=$('[data-bin="'+i+'"]',el);
 rect.classList.add('selected');
 tip.innerHTML=`<b>${p.range}</b><div class="pair">${statColumns[k]}<strong>${current}</strong></div>${S.compare?`<div class="pair">${T('上期')}<strong>${value(k,p.previous)}</strong></div>`:''}`;
 tip.hidden=false;
 const x=rect.x.baseVal.value+rect.width.baseVal.value/2;
 const width=tip.offsetWidth;
 tip.style.left=Math.max(0,x+width+14<el.clientWidth?x+12:x-width-12)+'px';
}
function hideBin(el){
 $('.ts-tooltip',el).hidden=true;
 $('[data-bin].selected',el)?.classList.remove('selected');
}
document.addEventListener('pointerover',e=>{
 if(!observedPlot)return;
 if(e.target.dataset.bin!=null)showBin(observedPlot,+e.target.dataset.bin);
 else if(document.activeElement!==observedPlot)hideBin(observedPlot);
});
document.addEventListener('focusin',e=>{
 if(e.target===observedPlot)showBin(observedPlot,selectedBin);
});
document.addEventListener('focusout',e=>{
 if(e.target===observedPlot)hideBin(observedPlot);
});
document.addEventListener('keydown',e=>{
 if(!observedPlot||e.target!==observedPlot)return;
 const last=chartData.length-1;
 if(e.key==='Enter'){e.preventDefault();openBin(selectedBin)?.catch(fail);return}
 if(e.key==='Escape'){hideBin(observedPlot);return}
 const next={ArrowLeft:selectedBin-1,ArrowRight:selectedBin+1,ArrowUp:selectedBin+1,ArrowDown:selectedBin-1,Home:0,End:last}[e.key];
 if(next!=null){e.preventDefault();showBin(observedPlot,Math.min(last,Math.max(0,next)))}
});
function alignMarkers(){
 // Keep the selection attached during a live resize. Only intentional changes glide.
 document.body.classList.add('resizing');
 positionMarkers();
 clearTimeout(markerTimer);
 markerTimer=setTimeout(()=>document.body.classList.remove('resizing'),120);
}

function comparisonRows(a,b){
 const metrics=[
   [T('请求数'),'requests'],[T('Token 总量'),'tokens'],
   [T('平均每次输入'),'avgInput'],[T('平均每次输出'),'avgOutput'],
   [T('缓存命中率'),'hit'],[T('预估费用'),'usd'],[T('缺价请求'),'unpriced']
 ];
 function number(row,k){
   if(k==='avgInput'||k==='avgOutput')
     return row.requests?Math.round((k==='avgInput'?row.input+row.cacheRead+row.cacheWrite:row.output)/row.requests):null;
   return row[k];
 }
 return metrics.map(([label,k])=>{
   const left=number(a,k),right=number(b,k);
   const max=k==='hit'?100:Math.max(left||0,right||0);
   const cell=(n,row)=>{
     const amount=n==null?'—':k==='hit'||k==='tokens'||k==='usd'?value(k,n):fmt(n);
     const star=k==='usd'&&n!=null&&row.unpriced?' *':'';
     const width=max&&n?Math.min(100,n/max*100):0;
     return `<div class="score"><b>${amount}${star}</b><span aria-hidden="true"><i style="width:${width}%"></i></span></div>`;
   };
   return `<div class="compare-row">${cell(left,a)}<span>${label}</span>${cell(right,b)}</div>`;
 }).join('');
}
