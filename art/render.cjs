// node render.cjs requires @resvg/resvg-js 2.6.2
const fs = require('fs'), path = require('path')
const {Resvg} = require('@resvg/resvg-js')
const ink='#17161d', paper='#ffedc4'
const seq=(n,f)=>Array.from({length:n},(_,i)=>f(i)).join('')
const G=(t,s)=>'<g transform="'+t+'">'+s+'</g>'
const rot=(a,s)=>G('rotate('+a+')',s)
function machine(frame,placement=false,teleporter=false){
 // In the placement mask solid surfaces hide the linework behind them.
 // Only structural strokes remain visible. ONI supplies the placement tint.
 function paint(c,s,w){
  if(placement){
   c=c==='none'?'none':c===ink?'white':'black'
   s=s===ink?'white':'none'
   w*=1.18
  }
  return ' fill="'+c+'" stroke="'+s+'" stroke-width="'+w+'"/>'
 }
 const P=(d,c='none',s=ink,w=1.8)=>'<path d="'+d+'"'+paint(c,s,w)
 const C=(x,y,r,c,s=ink,w=2)=>'<circle cx="'+x+'" cy="'+y+'" r="'+r+'"'+paint(c,s,w)
 const R=(x,y,w,h,r,c,s=ink,z=2)=>'<rect x="'+x+'" y="'+y+'" width="'+w+'" height="'+h+'" rx="'+r+'"'+paint(c,s,z)
 function bolt(x,y,a=18) {
  return G('translate('+x+' '+y+')',C(0,0,3.5,'#a7a197',ink,1.3)+C(-.8,-1,1.8,paper,'none')+rot(a,P('M-2 0h4', 'none', ink,1.15)))
 }
 function pipe(d,wide=20){
  if(placement) return '<path d="'+d+'" fill="none" stroke="white" stroke-width="'+(wide+6)+'"/>'+
   '<path d="'+d+'" fill="none" stroke="black" stroke-width="'+wide+'"/>'
  return P(d,'none',ink,wide+4)+P(d,'none','#353440',wide)+G('translate(-1 -2)',P(d,'none','#737179',wide*.59))+G('translate(-1 -5)',P(d,'none','#aaa7a1',1.3))
 }
  if (teleporter) {
   const active=frame>=0, cyan=active?'#8dfde3':'#657383'
   const arch='M29 260V105A71 71 0 0 1 171 105V260Z'
   function post(right) {
    return G(right?'translate(200 0) scale(-1 1)':'',
     pipe('M41 74H28Q14 74 14 92V232',12)+
     R(6,120,26,96,9,'#384458',ink,3)+R(10,126,18,82,5,'#dd8d43')+
     seq(5,i=>R(8,131+i*16,22,8,3,'#613f3a',ink,1.4)+P('M11 '+(133+i*16)+'h15','none','#f8c56a',2))+
     P('M18 255V103Q18 22 100 20V49Q48 51 48 107V255Z','#397188',ink,3)+
     P('M23 163V100Q24 39 84 27','none','#8ebfc2',3)+
     R(21,114,24,101,9,'#283348')+R(27,121,12,86,5,cyan)+
     P('M31 125v69','none',active?paper:'#a4a8aa',2)+
     seq(3,i=>R(20,137+i*24,26,6,2,'#4f8194',ink,1.5))+
     R(11,218,42,45,6,'#30465b',ink,3)+R(16,222,32,36,4,'#528496')+
     bolt(24,231)+bolt(39,250)+bolt(34,100)+bolt(52,54))
   }
   return P(arch,'#293044',ink,3)+post(false)+post(true)+
    P('M41 257V105A59 59 0 0 1 159 105V257Z','#c78145',ink,3)+
    P('M46 254V105A54 54 0 0 1 154 105V254Z','#ffd577',ink,1.6)+
    P('M53 251V105A47 47 0 0 1 147 105V251Z','#26364c')+
    P('M58 248V105A42 42 0 0 1 142 105V248Z',active?'url(#iris)':'url(#sleep)',cyan,3)+
    (active?seq(14,i=>{
     const x=65+i*23%70, y=116+(i*29+128-frame*16)%128
     return P('M'+x+' '+y+'v-'+(4+i%4*3),'none',i%3?'#a3faf2':paper,1.6)
    })+P('M61 238L76 95L83 240ZM91 242L119 72L112 241ZM123 238L137 114V235Z','#89faff44','none'):'')+
    G('translate(100 140)',C(0,-13,12,cyan,ink,2.6)+
     P('M-18 23V8Q-18 2 -11 2H11Q18 2 18 8V23H11V48H2L0 24L-2 48H-11V23Z',cyan,ink,2.6)+
     P('M-11 23V13M11 23V13','none',ink,2))+
    R(65,11,70,40,12,'#294656',ink,3)+R(70,15,60,29,9,'#5991a3')+
    R(76,20,48,19,6,'#242936')+seq(3,i=>P('M'+(85+i*13)+' 24l6 6l-6 5','none',active?'#79ffd4':'#e28b4d',3))+
    P('M15 251H185L196 286H4Z','#253044',ink,3)+
    R(21,251,158,16,5,'#70919c')+R(43,251,114,9,3,cyan)+
    R(10,267,180,19,4,'#efa64c',ink,3)+seq(8,i=>P('M'+(29+i*21)+' 269l-10 15h10l10 -15Z',ink,'none'))+
    R(5,283,190,14,4,'#343241',ink,3)+P('M12 287H188','none','#847f83',2)+bolt(21,290)+bolt(179,290)
  }

 // Top to bottom, matching the building cells and the four panel lamps.
 const ports=[
  {light:'#ffe15a',socket:
   P('M-8 -14H8L15 -7V7L8 14H-8L-15 7V-7Z','#353045',ink,1.5)+
   P('M-13 -6L-7 -12H6','none','#8e7f71',1.4)+
   P('M-2 -12H8L2 -3H9L-5 12L-2 2H-9Z','#ffda3f',ink,1.5)+
   P('M-6 0L-1 -10H5','none','#fff4a6',1.6)},
  {light:'#87f1ae',hue:'#a3dfc7',icon:C(-3,2,3,'#34434d',ink,1)+C(4,-2,2,'#34434d',ink,1)},
  {light:'#7cdbff',hue:'#7ab9e6',icon:P('M0 -6Q-8 3 -2 5Q8 7 0 -6','#34434d',ink,1)},
  {light:'#ffb95c',hue:'#e6a963',icon:R(-5,-4,10,9,1,'#46414a',ink,1.3)}
 ]
 function port(y,channel,right){
  const face=channel.socket
   ? (right?G('scale(-1 1)',channel.socket):channel.socket)
   : P('M-12 5L-5 -9L7 -9L13 2L7 10H-5Z',channel.hue,ink,1.5)+
     P('M-6 -7H6L9 -2','none',paper,1.6)+channel.icon
  return G('translate(50 '+y+')',
   R(-36,-26,80,52,12,'#252432',ink,2.6)+R(-31,-23,70,42,9,'#45414c')+
   P('M-27 -17Q-24 -21 -15 -20H29','none','#918a82',2)+
   C(2,2,24,'#211e29')+ C(0,0,23,'#918472')+C(-1,-1,19,'#efd499',ink,1.5)+
   C(0,0,16,'#42424e',ink,2.4)+C(1,1,12,'#242632',ink,1)+
   face+
   P('M-12 -18q7 -6 17 -3M-20 0l1 6','none',paper,1.4)+
   bolt(28,-14)+(channel.socket?'':bolt(28,12,75))+
   G('translate(-30 0) scale('+(right?-1:1)+' 1)',P('M-9 -8L1 0L-9 8Z',right?'#91e097':'#fff9d9',ink,1.7)))
 }
 function side(right){
  return (right?G('translate(300 0) scale(-1 1)',body()):body())
  function body(){return pipe('M50 50V351Q50 375 86 375H130',23)+
   P('M53 81V347','none','#252635',4)+
   seq(ports.length-1,i=>G('translate(50 '+(i*100+102)+')',
     R(-17,-13,35,26,4,'#76503e')+R(-15,-12,26,20,2,'#df8651','none')+
     seq(3,k=>P('M-16 '+(k*7-8)+'h32','none',ink,1.4))+P('M-11 -12V6','none','#ffca79',3)))+
   seq(ports.length,i=>pipe('M48 '+(50+100*i)+'H122',26))+
   seq(ports.length,i=>port(50+i*100,ports[i],right))}
 }
 function core(frame){
  const on=frame>=0, theta=Math.max(frame,0)*45
  let dial=C(0,4,94,'#15141c',ink,3)+C(0,0,93,'#54474c',ink,3)+C(0,-2,89,'#bf783b')+
  C(-1,-4,85,'#f6c767',ink,1.4)+C(0,0,78,'#825242')+C(0,0,74,'#292833')+
  P('M-79 -32Q-62 -74 -15 -85M-47 -67l6 -2M32 -80Q53 -73 64 -55','none','#fff5bf',3.1)+
  seq(12,i=>rot(i*30,bolt(0,-83,i*28)+P('M11 -78l2 -10M14 -78l2 -7','none',ink,1)))+
  C(0,0,69,on?'#5bacbb':'#4f6378',ink,2)+C(0,0,63,on?'url(#iris)':'url(#sleep)',ink,2.4)+
  seq(32,i=>rot(11.25*i,P('M0 -64v'+(i%4===0?5:2),'none',ink,1.4)))
  if(on)dial+=rot(theta,seq(3,i=>rot(i*120,P('M-50 12Q-65 -29 -22 -48Q13 -60 36 -33Q5 -47 -20 -22Q-5 -31 8 -27Q-13 -24 -25 -9Q-49 9 -31 37Q-47 32 -50 12Z','#71efe1','none')+
  P('M-51 -10Q-35 -56 11 -42Q-21 -45 -38 -21Z','#efffe0','none')+
  P('M-42 15Q-40 -11 -19 -21Q-38 -2 -28 14Z','#f2ffdc','none')+
  P('M-29 21Q-44 -3 -12 -16Q-30 1 -10 13Q-10 19 -29 21Z','#caffea','none')))+
  C(0,0,16,'#232846','#4364ab',4)+C(1,2,9,'#12182f','none')+
  seq(10,i=>rot(i*36,C(0,-(24+i*3%30),1.3,'#fffed7','none'))))
  else dial+=seq(8,i=>rot(45*i,P('M-20 -55Q-1 -30 8 -14L-8 -9','none',placement?ink:'#272c40',2)))+C(0,0,15,'#222437',ink,2)+C(0,0,8,'#6a7284','#131b2d',2)
  if(!placement) dial+=P('M-53 -24L-20 -56Q-37 -52 -47 -40ZM-54 -10L-9 -56L-3 -56L-54 -4ZM27 49L52 24L44 39Z','#ffffff88','none')+
  P('M-38 3l4 -4m-1 5l16 -16m63 3l4 -7m-13 39l8 -10','none','#e0fff5',1.4)
  return G('translate(150 164)',dial)
 }
 let on=frame>=0
 return P('M70 377H233L246 397H51Z','#2c2930',ink,3)+
 P('M91 77L92 32Q92 17 105 17H197L212 30V75Z','#42404b',ink,3)+
 pipe('M113 54V29Q113 16 127 16H169Q186 16 186 33V51',13)+
 side(false)+side(true)+
 P('M77 372L88 48L105 36H198L215 51L226 371L212 393H91Z','#264353',ink,3)+
 P('M82 374L92 53L101 42H193L204 55L212 372L202 385H90Z','#437589',ink,1.5)+
 P('M87 289l4 -231l9 -14h91l-2 6h-83l-7 17Z','#95bbc0','none')+
 P('M97 239L101 381H212L207 252Z','#305163','none')+
 P('M77 75L81 52L97 39H205L219 51L223 78L206 90L95 89Z','#397089',ink,2.6)+
 P('M82 58L97 43H202L208 48L97 49Z','#9fc1bf','none')+
 P('M68 83L71 66L87 59H211L228 72L232 92L210 103H90Z','#234050')+
 R(111,49,78,25,7,'#22232c')+R(116,53,68,14,4,on?'#62ddb0':'#925b47',ink,1.5)+
 seq(8,i=>P('M'+(122+i*8)+' 54l-3 11','none',ink,1.5))+bolt(96,58)+bolt(204,58,65)+
 core(frame)+
 P('M83 251L102 238Q148 263 199 238L218 249L221 345L212 367H90L81 351Z','#213746',ink,2.5)+
 P('M86 256L100 244Q143 271 196 244L207 252L212 344L202 358H92L85 346Z','#528496',ink,1.6)+
 P('M90 263L100 251Q135 271 159 265L153 271L102 259Z','#a7cacc','none')+
 R(93,274,113,67,8,'#24394b')+R(98,278,104,57,5,'#c1b293',ink,1.4)+
 C(126,306,25,'#2f2b35')+C(125,304,20,'#fff1bd',ink,1.5)+
 seq(9,i=>G('translate(125 304)',rot(-112+i*28,P('M0 -18v5','none',i>6?'#cb4735':ink,1.8))))+
 G('translate(125 304)',rot(on?38+Math.sin(frame*Math.PI/4)*25:-77,P('M-2 5L0 -16L2 5Z','#d2583d',ink,1)))+
 C(125,304,3,'#343543',ink,1.5)+P('M109 315Q126 322 141 314','none','#857966',1.4)+
 R(155,284,40,45,4,'#48424a')+
 seq(ports.length,i=>R(160,288+i*10,30,7,2,on?ports[i].light:'#8a817d',ink,1.5)+P('M163 '+(290+i*10)+'h18','none',on?'#fffada':'#b7b3a8',1.5))+
 bolt(94,349)+bolt(202,349,55)+
 P('M68 390L72 370L87 360H211L228 370L235 391Z','#524a4c',ink,2.8)+
 R(82,363,131,20,3,'#e6a44c')+seq(6,i=>P('M'+(95+i*20)+' 364l-11 18h10l11 -18Z',placement?ink:'#2a2831','none'))+
 P('M83 365H211','none','#ffe099',1.6)+
 R(60,382,180,15,4,'#343241',ink,2.8)+P('M64 386H231','none','#847f83',2.2)+
 seq(2,i=>G('translate('+(69+i*154)+' 371)',R(-8,-5,18,25,3,'#5d6064')+bolt(1,4)))+
 P('M83 222l5 8m-6 -5l3 5m109 32l6 -8m-5 10l5 -5m-102 83l12 8m-10 -5l5 4m75 3l13 -8M60 215l-5 8m3 -8l-5 6','none','#141820',1)
}
const defs='<defs><radialGradient id="iris"><stop stop-color="#162349"/><stop offset=".35" stop-color="#9472ce"/><stop offset=".7" stop-color="#3857a1"/><stop offset="1" stop-color="#183048"/></radialGradient><radialGradient id="sleep" cx=".34" cy=".3"><stop stop-color="#7594a7"/><stop offset="1" stop-color="#33394d"/></radialGradient></defs>'
function raster(body,w,h,out){
 const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+w+'" height="'+h+'" stroke-linejoin="round" stroke-linecap="round">'+defs+body+'</svg>'
 fs.writeFileSync(out,new Resvg(svg).render().asPng())
}
function render(name, width, height, sheetHeight, teleporter=false) {
const dir=path.resolve(__dirname,'../package/anim/assets',name)
fs.mkdirSync(dir,{recursive:true})
const prefix=teleporter?'teleporter-':''
const draw=(frame,placement)=>machine(frame,placement,teleporter)
const frames=[-1,0,1,2,3,4,5,6,7]
const x=i=>6+i%3*(width+30),y=i=>6+Math.floor(i/3)*(height+40)
const placeIndex=frames.length
const place='<defs><mask id="place-lines" maskUnits="userSpaceOnUse" x="0" y="0" width="'+width+'" height="'+height+'">'+
 draw(-1,true)+'</mask></defs><rect width="'+width+'" height="'+height+'" fill="white" mask="url(#place-lines)"/>'
const tiles=frames.map(frame=>draw(frame)).concat(place)
raster(tiles.map((tile,i)=>G('translate('+x(i)+' '+y(i)+')',tile)).join(''),1024,sheetHeight,path.join(dir,name+'_0.png'))
raster(G('scale(2)',draw(1)),width*2,height*2,path.join(__dirname,prefix+'preview.png'))
raster('<rect width="'+width+'" height="'+height+'" fill="#454860"/>'+place,width,height,path.join(__dirname,prefix+'placement.png'))
// Klei BILD v10 and ANIM v5. Each world cell spans 200 animation units.
function hash(s){let h=0;for (let c of s.toLowerCase())h=(Math.imul(h,65599)+c.charCodeAt())|0;return h}
let out=[]
const raw=s=>out.push(Buffer.from(s))
function int(...ns){for(let n of ns){let b=Buffer.alloc(4);b.writeInt32LE(n);out.push(b)}}
function float(...ns){for(let n of ns){let b=Buffer.alloc(4);b.writeFloatLE(n);out.push(b)}}
function str(s){int(Buffer.byteLength(s));raw(s)}
function table(names){int(names.length);for(let key of names){int(hash(key));str(key)}}
function save(suffix){fs.writeFileSync(path.join(dir,name+suffix+'.bytes'),Buffer.concat(out));out=[]}
const symbols={ui:[1],place:[placeIndex],device:frames.map((_,i)=>i)}
raw('BILD');int(10,3,11);str(name)
for(let [key,ids] of Object.entries(symbols)){
 int(hash(key),hash(key),0,0,ids.length)
 ids.forEach((id,i)=>{
  int(i,1,0)
  const k=key==='ui'?.5:2
  float(0,0,width*k,height*k,x(id)/1024,y(id)/sheetHeight,(x(id)+width)/1024,(y(id)+height)/sheetHeight)
 })
}
table(Object.keys(symbols));save('_build')
const clips={ui:[0],place:[0],idle:[0],off:[0],connected:[1],working:[1,2,3,4,5,6,7,8]}
raw('ANIM');const total=Object.values(clips).flat().length;int(5,total,total,Object.keys(clips).length)
for(let [key,ids] of Object.entries(clips)){
 str(key);int(hash(name));float(10);int(ids.length)
 const sym=key==='ui'||key==='place'?key:'device',k=key==='ui'?.5:2
 for(let id of ids){
  float(0,-height*k/2,width*k,height*k);int(1,hash(sym),id,hash(sym),0)
  float(1,1,1,1,1,0,0,1,0,-height*k/2,0)
 }
}
int(1);table([...new Set([name,...Object.keys(symbols),...Object.keys(clips)])]);save('_anim')

}
render('interdimensional_link',300,400,2048)
render('interdimensional_teleporter',200,300,2048,true)
