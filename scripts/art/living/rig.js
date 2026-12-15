// Inlined into both offline viewers by review.py. All mesh and motion
// packets come from the Unity importer inputs and the captured rig poses.
const canvas=$('view'),gl=canvas.getContext('webgl2',{antialias:true,alpha:true,premultipliedAlpha:false});
function fail(message){$('loading').hidden=false;$('loading').textContent=message;throw Error(message)}
if(!gl) fail("This viewer needs WebGL 2. Open it in a browser with hardware acceleration enabled, or use the GLB file.");
const bind=(attr,fn)=>document.querySelectorAll('[data-'+attr+']').forEach(el=>el.onclick=()=>fn(el.dataset[attr]));
function activate(attr,value){document.querySelectorAll('[data-'+attr+']').forEach(el=>{
 const active=String(value)===el.dataset[attr];el.classList.toggle('active',active);el.setAttribute('aria-pressed',String(active));
})}
function shader(type,body){
 const src=gl.createShader(type);gl.shaderSource(src,body);gl.compileShader(src);
 if(!gl.getShaderParameter(src,gl.COMPILE_STATUS))fail(gl.getShaderInfoLog(src));return src
}
const prg=gl.createProgram();
gl.attachShader(prg,shader(gl.VERTEX_SHADER,`#version 300 es
layout(location=0)in vec3 position;
layout(location=1)in vec3 normal;
layout(location=2)in vec2 texcoord;
layout(location=3)in vec4 colors;
layout(location=4)in vec3 dn;
layout(location=5)in vec3 dp;
layout(location=6)in vec2 joints;
layout(location=7)in float weight;
uniform vec4 palette[69];
uniform bool animated;
vec3 moveBone(vec4 v, int bone) {
 int i=bone*3;
 return vec3(dot(v,palette[i]),dot(v,palette[i+1]),dot(v,palette[i+2]));
}
vec3 transform(vec3 v,float w){
 if(!animated)return v;
 vec4 q=vec4(v,w);
 return mix(moveBone(q,int(joints.x)),moveBone(q,int(joints.y)),weight);
}
uniform mat3 camera;uniform vec3 center;uniform vec2 scale;uniform float mixFit;
out vec3 N;out vec2 uv;out vec4 paint;
void main(){
 vec3 p=(transform(position+mixFit*dp,1.)-center)*camera;
 N=transform(normal+dn*2.0*mixFit,0.)*camera;
 uv=texcoord;paint=colors;
 gl_Position=vec4(p.xy*scale,-p.z*.38,1.0);
}`));
gl.attachShader(prg,shader(gl.FRAGMENT_SHADER,`#version 300 es
precision highp float;
in vec3 N;in vec2 uv;in vec4 paint;
uniform sampler2D tex;uniform int lighting;out vec4 result;
vec3 srgb(vec3 c){return mix(c*12.92,1.055*pow(max(c,vec3(.00001)),vec3(1.0/2.4))-.055,step(vec3(.0031308),c));}
void main(){
 vec3 n=normalize(N),v=vec3(0.,0.,1.);
 vec3 L=normalize(lighting==1?vec3(-.92,.4,.11):vec3(-.38,.57,.74));
 float tag=paint.a*255.;
 vec3 albedo=texture(tex,uv).rgb*pow((paint.rgb+.055)/1.055,vec3(2.4));
 float skin=step(10.,tag)*(1.-step(52.,tag)),metal=step(160.,tag),glass=step(202.,tag);
 float lit=clamp(dot(n,L)*(.64-skin*.17)+.36+skin*.17,0.,1.);
 float rim=1.-clamp(dot(n,v),0.,1.);rim*=rim;
 vec3 bounce=mix(vec3(.18,.125,.106),vec3(.46,.52,.63),n.y*.5+.5)+skin*vec3(.098,.076,.065);
 float exposure=lighting==3?.17:1.;
 vec3 light=mix(vec3(.052,.078,.148),bounce*(lighting==1?.48:1.)+vec3(lit*.703),exposure);
 float s=clamp(dot(n,normalize(L+v)),0.,1.);
 float s8=pow(s,8.),s32=pow(s,32.);
 float sheen=step(70.,tag)*(1.-metal);
 vec3 glint=vec3(s32*(.005+.008*skin+.021*sheen))+metal*(s8*.11+s32*s32*.71)*mix(sqrt(albedo),vec3(1.),.39);
 vec3 edge=rim*(vec3(.057,.078,.106)+metal*.12)*(.3+.7*lit);
 vec3 c=albedo*(light+glass*.17)+(glint+edge)*(.12+.88*exposure);
 if(tag>240.) c=albedo*1.49;
 if(lighting==2)c=vec3(.68,.61,.49)*(.17+.68*max(0.,dot(n,L))+.12*n.y)*pow(paint.r,.23)+.07*s32;
 result=vec4(srgb(c),1.);
}`));
gl.linkProgram(prg);if(!gl.getProgramParameter(prg,gl.LINK_STATUS))fail(gl.getProgramInfoLog(prg));gl.useProgram(prg);
const uniforms={};
for(const k of ['center','camera','scale','mixFit','lighting','animated','palette'])uniforms[k]=gl.getUniformLocation(prg,k);
gl.enable(gl.DEPTH_TEST);gl.enable(gl.CULL_FACE);gl.clearColor(0,0,0,0);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,true);
const clamp=(n,a,b)=>Math.min(Math.max(n,a),b),deg=Math.PI/180;
function bytes(s){const b=atob(s),d=new Uint8Array(b.length);for(let i=0;i<b.length;i++)d[i]=b.charCodeAt(i);return d}
function upload(source){
 source.buffers=[];
 const vao=gl.createVertexArray();gl.bindVertexArray(vao);
 for(const [type,name] of [[gl.ARRAY_BUFFER,'vertices'],[gl.ELEMENT_ARRAY_BUFFER,'indices']]){
  const buf=gl.createBuffer();source.buffers.push(buf);gl.bindBuffer(type,buf);gl.bufferData(type,bytes(source[name]),gl.STATIC_DRAW);
  source[name]=null;
 }
 function attr(i,k,type,norm,off){gl.enableVertexAttribArray(i);gl.vertexAttribPointer(i,k,type,norm,44,off)}
 attr(0,3,gl.FLOAT,false,0);attr(1,3,gl.SHORT,true,12);attr(2,2,gl.UNSIGNED_SHORT,true,18);
 attr(3,4,gl.UNSIGNED_BYTE,true,22);attr(4,3,gl.SHORT,true,26);attr(5,3,gl.FLOAT,false,32);
 if(source.skin){
  const skin=gl.createBuffer();source.buffers.push(skin);gl.bindBuffer(gl.ARRAY_BUFFER,skin);
  gl.bufferData(gl.ARRAY_BUFFER,bytes(source.skin),gl.STATIC_DRAW);source.skin=null;
  gl.enableVertexAttribArray(6);gl.vertexAttribPointer(6,2,gl.UNSIGNED_BYTE,false,4,0);
  gl.enableVertexAttribArray(7);gl.vertexAttribPointer(7,1,gl.UNSIGNED_SHORT,true,4,2)
 }
 source.vao=vao;return source;
}
async function texture(a){
 if(!a.texture)a.texture=(async()=>{
  const image=new Image();image.src='data:image/png;base64,'+a.atlas;await image.decode();
  const tx=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,tx);
  gl.texImage2D(gl.TEXTURE_2D,0,gl.SRGB8_ALPHA8,gl.RGBA,gl.UNSIGNED_BYTE,image);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
  gl.generateMipmap(gl.TEXTURE_2D);a.atlas=null;return tx;
 })();
 return a.texture;
}
function asset(key){return JSON.parse($('data-'+key).textContent)}
const boneFloats=23*12,transforms=new Float32Array(boneFloats);

function posePalette(clip,position){
 const count=clip.length/boneFloats;
 const first=Math.min(Math.floor(position),count-2),f=position-first;
 for(let i=0,k=first*boneFloats;i<boneFloats;i++,k++)
  transforms[i]=(1-f)*clip[k]+f*clip[k+boneFloats];
 gl.uniform4fv(uniforms.palette,transforms);
}
function orbit(yaw,pitch){
 const a=yaw*deg,b=pitch*deg,c=Math.cos(a),s=Math.sin(a),p=Math.cos(b),q=Math.sin(b);
 return [c,0,s,s*q,p,-c*q,-s*p,q,c*p];
}
