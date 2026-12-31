const $=s=>document.querySelector(s)
const paths={
 sun:'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5m11 11L19 19M5 19l1.5-1.5m11-11L19 5M17 12a5 5 0 1 0-10 0 5 5 0 1 0 10 0',
 moon:'M21 14A9 9 0 0 1 10 3a9.4 9.4 0 1 0 11 11Z',
 expand:'M3 9V3h6m6 0h6v6m0 6v6h-6m-6 0H3v-6',
 help:'M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0M9 9a3 3 0 1 1 4 3q-1 0-1 2m0 3v.1',
 compare:'M3 4h7v16H3zM14 4h7v16h-7z',
 pin:'M14 3l7 7-4 1-4 4-1 5-8-8 5-1 4-4zM8 16l-6 6',
 heart:'M12 21 3 12C-2 5 7 0 12 7c5-7 14-2 9 5Z',
 bolt:'M14 2 4 14h7l-1 8 10-13h-7z',
 back:'M20 12H4m7-7-7 7 7 7',
 reset:'M4 5v6h6M4 11a8 8 0 1 1 2 7'
}
function icon(k,c='currentColor'){
 return `<svg width="22" height="22" viewBox="0 0 24 24" stroke="${c}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" fill="${['heart','bolt'].includes(k)?c:'none'}" aria-hidden="true"><path d="${paths[k]}"/></svg>`
}
const styles=[
 ['Hearthstone','hearth','ffbe60','ad7144','705240'],
 ['Field Journal','journal','fff2cd','d0ab6e','31926d'],
 ['Signal','signal','66f5de','4595bf','274363'],
 ['Field Journal Light','journal compact','fff3d5','ecdfbb','176044'],
 ['Field Journal Dark','journal compact dark','ffbe60','81694f','44382f']
]
const originals=[0,1,2],journals=[3,4]
const screens=['HUD','Inventory','Crafting','Pause','Comfort','Title']
const recipes={
 glowwick:[4,{stout_pole:1,embercoal:1,fiber_cord:1}],
 fiber_cord:[2,{reed_fiber:3}],
 stout_pole:[4,{work_plank:2}],
 work_plank:[6,{branchwood_log:1}],
 build_table:[1,{work_plank:8,fiber_cord:2}]
}
const initial={flint_pickaxe:1,flint_spade:1,flint_axe:1,glowwick:6,berry_cluster:8,work_plank:24,graystone:16,water_flask:1,field_bandage:3,meadow_turf:12,stout_pole:3,embercoal:2,fiber_cord:1,reed_fiber:6,branchwood_log:4,raw_rosycopper:2,clay_lump:5,bedroll:1,flatbread:3,sapling:2}
const themes=['hearthstone','journal','signal','light','dark']
const initialTheme=themes.indexOf(location.hash.slice(1))
let theme=initialTheme<0?3:initialTheme,screen='HUD',compare=false,night=false,full=false,origin='Pause'
window.addEventListener('hashchange',()=>{
 const next=themes.indexOf(location.hash.slice(1))
 act('style:'+(next<0?3:next))
})
let stock,belt,pack,selected,item,recipe,pin,notice,turn,angle,hand
function reset(){
 stock={...initial}
 belt=Object.keys(stock).slice(0,10)
 pack=Object.keys(stock).slice(10)
 selected=0;item=pack[0];recipe=pin='glowwick';notice=''
 turn='Snap';angle=45;hand='Right'
}
reset()
const nameOf=k=>k==='flint_pickaxe'?'Knapped Flint Pickaxe':k.replaceAll('_',' ').replace(/\b\w/g,m=>m.toUpperCase())
const art=k=>`<img src="../../../../Assets/Blockiverse/Art/Textures/Items/${k}.png" alt="">`
function button(action,label,css='',active=null,title='',disabled=false){
 const hint=title&&css!=='slot'?'title="'+title+'"':''
 return `<button data-action="${action}" class="${css}" ${active===null?'':'aria-pressed="'+active+'"'} ${hint} ${title?'aria-label="'+title+'"':''} ${disabled?'disabled':''}>${label}</button>`
}
const go=(s,label=s,css='')=>button('go:'+s,label,css)
function slot(k,i,inPack=false){
 const label=nameOf(k)+' × '+stock[k]
 const tip=journals.includes(theme)||screen==='Inventory'?'<div class="plate tip" aria-hidden="true">'+nameOf(k)+'</div>':''
 return button((inPack?'item:':'slot:')+i,art(k)+(stock[k]!==1?'<span>'+stock[k]+'</span>':'')+tip,'slot',inPack?item===k:selected===i,label,!stock[k]&&screen==='HUD')
}
const hotbar=()=>'<div class="hotbar plate">'+belt.map((k,i)=>slot(k,i)).join('')+'</div>'
function needs(k){
 return Object.entries(recipes[k][1]).map(([id,n])=>`<div class="row">${art(id)}${nameOf(id)}<span>${stock[id]>=n?'✓':'Need'} ${stock[id]}/${n}</span></div>`).join('')
}
const ready=k=>Object.entries(recipes[k][1]).every(([id,n])=>stock[id]>=n)
function hud(t){
 const light=t===1||t===3
 const meter=(symbol,n,color)=>`<div class="meter" aria-label="${symbol==='heart'?'Health':'Stamina'} ${n}">${icon(symbol,color)}<i style="--value:${n}%;--fill:${color}"></i>${n}</div>`
 return `<div class="plate time">${icon(night?'moon':'sun')} Day 18　·　${night?'21:32':'14:32'}　·　Meadow</div>
 <div class="plate vitals">${meter('heart',80,light?'#ae3924':'#ff7869')}${meter('bolt',65,light?'#176044':'#8be2aa')}</div>
 ${pin?`<div class="plate pin"><div class="row">${icon('pin')}<em>Pinned recipe</em></div>
 <div class="row">${art(pin)}<b>${nameOf(pin)}</b><span>×${recipes[pin][0]}</span></div>${needs(pin)}</div>`:''}
 <div class="aim"></div><div class="plate target">${art('raw_rosycopper')}<div><b>Rosycopper Bloom</b>${belt[selected]==='flint_pickaxe'?'Mine · 2.0 s':'Equip a pickaxe to mine'}</div></div>
 <div class="belt">${journals.includes(t)?'':'<div class="plate equipped">'+nameOf(belt[selected])+'</div>'}${hotbar()}</div>`
}
function panel(title,inside,back='HUD'){
 return `<div class="panel plate"><div class="row"><h1>${title}</h1>${go(back,icon('back')+(back==='HUD'?'Resume':'Back'))}</div>${inside}</div>`
}
function content(t){
 if(screen==='HUD')return hud(t)
 if(screen==='Crafting')return panel('Handcraft',`<div class="two"><div class="stack">${Object.keys(recipes).map(k=>button('recipe:'+k,art(k)+nameOf(k),'',recipe===k)).join('')}</div>
 <div class="detail"><div class="row"><b>${nameOf(recipe)} ×${recipes[recipe][0]}</b>${art(recipe)}</div>
 <div class="requirements"><em>Materials · Have / Need</em>${needs(recipe)}</div>
 <div class="notice" role="status">${notice||(!ready(recipe)?'Gather missing materials':'Ready to craft')}</div>
 <div class="actions">${button('pin',icon('pin')+(pin===recipe?'Unpin':'Pin'))}${button('craft','Craft ×'+recipes[recipe][0],'primary',null,'',!ready(recipe))}</div></div></div><div class="row">${go('Inventory')}<span>${pin?'Pinned · '+nameOf(pin):'No pinned recipe'}</span></div>`)
 if(screen==='Inventory')return panel('Inventory',`<div class="two packview"><div class="stack"><em>Backpack</em><div class="pack">${pack.map((k,i)=>slot(k,i,true)).join('')}</div></div>
 <div class="detail"><div class="row">${art(item)}<b>${nameOf(item)} ×${stock[item]}</b></div>
 ${button('swap','Swap with slot '+(selected+1),'primary',null,'',!stock[item])}</div></div>
 <div class="row"><em>Hotbar · Choose destination</em>${go('Crafting','Handcraft →')}</div>
 <div class="hotbar">${belt.map((k,i)=>slot(k,i)).join('')}</div>`)
 if(screen==='Comfort'){
 const choices=(label,cmd,options,value)=>`<div class="row"><b>${label}</b><div class="actions">${options.map(v=>button(cmd+':'+v,v,'',value===v)).join('')}</div></div>`
 return panel('Comfort',choices('Dominant hand','hand',['Left','Right'],hand)+choices('Turning','turn',['Snap','Smooth'],turn)+(turn==='Snap'?choices('Snap angle','angle',['30°','45°','60°'],angle+'°'):'')+'<div>Preview settings only</div>',origin)
 }
 const title=screen==='Title'
 return `<div class="panel plate title"><div>${art(title?'meadow_turf':'campfire').replace('<img','<img class="hero"')}<h1>${title?'Blockiverse VR':'Paused'}</h1><p>Meadow　·　Survival　·　Day 18</p></div><div class="stack">
 ${go('HUD',title?'Continue':'Resume','primary')}${title?'':go('Inventory')}${go('Comfort','Comfort settings')}${title?'':go('Title','Return to title')}</div></div>`
}
function fit(){
 document.querySelectorAll('.scene').forEach(el=>el.style.setProperty('--zoom',Math.min(el.clientWidth/1440,el.clientHeight/810)))
}
function render(){
 const focus=document.activeElement.dataset.action
 document.body.className=(full?'full ':'')+(night?'night':'')
 $('nav').innerHTML=screens.map(s=>button('go:'+s,s,'',s===screen)).join('')
 $('aside').innerHTML=[['light',night?'sun':'moon',night?'Daylight':'Night'],['reset','reset','Reset sample data'],['help','help','Study guide'],['full','expand','Hide review controls']].map(([cmd,k,title])=>button(cmd,icon(k),'',null,title)).join('')
 const revised=journals.includes(theme)
 const group=revised?journals:originals
 $('#styles').innerHTML=styles.map(([label,,...colors],i)=>{
  return button('style:'+i,'<span class="palette">'+colors.map(c=>'<i style="background:#'+c+'"></i>').join('')+'</span>'+label,'',!compare&&theme===i)
 }).join('')
 $('#tools').innerHTML=button('compare',icon('compare')+'Compare','',compare)
 const main=$('main')
 main.className=compare?'compare':''
 main.innerHTML=(compare?group:[theme]).map(t=>`<section class="scene ${screen==='HUD'?'':'menu'}" aria-label="${styles[t][0]}">
 <div class="stage game ${styles[t][1]}">${content(t)}</div>
 ${compare?button('style:'+t,styles[t][0]+' ↗','tag'):''}</section>`).join('')+(full?button('full','Exit preview','restore'):'')
 fit()
 if(focus)document.querySelector('[data-action="'+focus+'"]')?.focus({preventScroll:true})
}
function act(action){
 const [cmd,v]=action.split(':')
 notice=''
 switch(cmd){
 case 'style':theme=+v;compare=false;break
 case 'compare':compare=!compare;break
 case 'go':if(v==='Comfort'&&screen!=='Comfort')origin=screen==='Title'?'Title':'Pause'
 screen=v;break
 case 'help':$('dialog').showModal();return
 case 'full':full=!full;break
 case 'light':night=!night;break
 case 'reset':reset();break
 case 'slot':if(stock[belt[v]]||screen==='Inventory')selected=+v;break
 case 'item':item=pack[v];break
 case 'swap':pack[pack.indexOf(item)]=belt[selected];[item,belt[selected]]=[belt[selected],item];break
 case 'recipe':recipe=v;break
 case 'pin':pin=recipe===pin?null:recipe;break
 case 'craft':{
 if(!ready(recipe))return
 const [n,inputs]=recipes[recipe]
 for(const [k,count] of Object.entries(inputs))stock[k]-=count
 if(!(recipe in stock)){stock[recipe]=0;pack.push(recipe)}
 stock[recipe]+=n
 if(!stock[belt[selected]])selected=belt.findIndex(k=>stock[k])
 notice='Crafted '+n+' · '+stock[recipe]+' in inventory'
 break
 }
 case 'turn':turn=v;break
 case 'angle':angle=parseInt(v);break
 case 'hand':hand=v;break
 }
 if(screen!=='Inventory'&&!stock[belt[selected]])selected=belt.findIndex(k=>stock[k])
 render()
}
document.addEventListener('click',e=>{
 const btn=e.target.closest('[data-action]')
 if(btn)act(btn.dataset.action)
 else if(compare&&e.target.closest('.scene'))act(e.target.closest('.scene').querySelector('.tag').dataset.action)
})
document.addEventListener('keydown',e=>{
 if($('dialog').open||e.ctrlKey||e.altKey||e.metaKey)return
 if(e.key==='Escape'&&(full||compare||screen!=='Title'))act(full?'full':compare?'compare':'go:'+(screen==='Comfort'?origin:screen==='HUD'?'Pause':'HUD'))
 if(/^\d$/.test(e.key)&&['Inventory','HUD'].includes(screen))act('slot:'+((+e.key+9)%10))
})
window.addEventListener('resize',fit)
render()
