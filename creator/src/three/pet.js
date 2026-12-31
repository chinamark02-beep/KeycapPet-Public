import * as THREE from 'three';
import {createPetLighting,createKeyProbe} from './pet-light.js';
import leftView from './left-view.json';

// Desk-space Kick75 preset shared by all fixed left views. Apply roll before
// projecting the bounding corners, never as a rotation of the baked image.
const DEG=Math.PI/180;
const az=leftView.azimuth*DEG;
const directions = {
  top:[0,1,0], typing:[0,Math.tan(56*Math.PI/180),1],
  front:[.42,.75,1.28], left:[Math.sin(az),Math.tan(leftView.elevation*DEG),Math.cos(az)], rear:[.55,-.43,-1.08],
};
const amber=new THREE.Color(0xffbd4c);

export function prepareKeys(keys) {
  const byCode=new Map();
  for(const {obj,code} of keys){
    if(byCode.has(code))throw new Error('Duplicate keyboard code '+code);
    // Geometry and maps can be shared by caps and legends, but local animation
    // must never tint a neighbouring key that uses the same source material.
    const local=new Map();
    function own(m){
      if(!local.has(m)){
        const copy=m.clone();
        copy.onBeforeCompile=m.onBeforeCompile;
        copy.customProgramCacheKey=m.customProgramCacheKey;
        local.set(m,copy);
      }
      return local.get(m);
    }
    obj.traverse(n=>{
      if(n.isMesh)n.material=Array.isArray(n.material)?n.material.map(own):own(n.material);
    });
    byCode.set(code,{obj, rest:obj.position.clone(), depth:0, held:false, pending:false, minimum:0,
      surfaces:Array.from(local.values(),m=>({m,color:m.color?.clone(),glow:m.emissive?.clone(),
        alpha:m.opacity,transparent:m.transparent}))});
  }
  return byCode;
}

export function finishKey(k,effect) {
  for(const s of k.surfaces){
    const m=s.m,t=k.depth;
    if(s.color){
      m.color.copy(s.color);
      if(effect==='tone')m.color.multiplyScalar(1-.53*t);
      if(effect==='color')m.color.lerp(amber,.82*t);
    }
    if(s.glow){
      m.emissive.copy(s.glow);
      if(effect==='color')m.emissive.lerp(amber,.64*t);
    }
    const blend=effect==='opacity'||s.transparent;
    if(m.transparent!==blend){m.transparent=blend;m.needsUpdate=true;}
    m.opacity=s.alpha*(effect==='opacity'?.58+.42*t:1);
  }
}

export function startPet(buildModel){
  boot(buildModel).catch(error=>{
    document.getElementById('error').textContent='三维模型载入失败，请确认设备支持 WebGL 2。';
    window.keycapPetError?.(String(error?.message||error));
    console.error(error);
  });
}

async function boot(buildModel){
  const canvas=document.querySelector('canvas');
  const renderer=new THREE.WebGLRenderer({canvas,alpha:true,antialias:true,powerPreference:'low-power'});
  const gl=renderer.getContext(), info=gl.getExtension('WEBGL_debug_renderer_info');
  const software=info&&/swiftshader|llvmpipe|softpipe|basic render driver|warp rasterizer/i.test(gl.getParameter(info.UNMASKED_RENDERER_WEBGL));
  renderer.outputColorSpace=THREE.SRGBColorSpace;
  renderer.setClearColor(0,0);
  renderer.toneMapping=THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure=.83;
  renderer.shadowMap.enabled=true;
  renderer.shadowMap.autoUpdate=false;
  renderer.shadowMap.type=THREE.PCFShadowMap;
  const scene=new THREE.Scene(), assembly=new THREE.Group();
  scene.add(assembly);
  const model=await buildModel(THREE,assembly);
  const {travel=3.5}=model;
  const axis=model.pressAxis.clone().normalize();
  const byCode=prepareKeys(model.keys);
  model.prepareSurfaces?.(THREE, renderer, assembly, byCode);
  const bounds=new THREE.Box3().setFromObject(assembly,true);
  const center=bounds.getCenter(new THREE.Vector3()), size=bounds.getSize(new THREE.Vector3());
  const corners=[];
  for(const x of [bounds.min.x,bounds.max.x])
    for(const y of [bounds.min.y,bounds.max.y])
      for(const z of [bounds.min.z,bounds.max.z])corners.push(new THREE.Vector3(x,y,z).sub(center));
  const radius=Math.max(...corners.map(p=>p.length()));
  const cam=new THREE.PerspectiveCamera(28,1,.5,5000);
  const ortho=new THREE.OrthographicCamera(-1,1,1,-1,.5,5000);
  const setLighting=(model.createLighting||createPetLighting)(THREE,renderer,scene,size);
  const setProbe=createKeyProbe(THREE,scene,renderer,byCode.get(model.reflectionKey));
  const dir=new THREE.Vector3(),right=new THREE.Vector3(),up=new THREE.Vector3();
  const moving=new Set();
  let width=1,height=1,current='top',free=false,yaw=0,pitch=Math.PI/2;
  let frame=0,last=0,effect='tone',ready=false,hostSized=false;
  let detailed=true,settleTimer=0;
  function camera(){return current==='top'&&!free ? ortho : cam;}
  function fit(){
    const aspect=width/height, view=camera(), range=Math.max(100,size.length()*2.1);
    view.position.copy(center).addScaledVector(dir,range);
    view.up.set(0,1,0);
    if(view===ortho)view.up.set(0,0,-1);
    view.lookAt(center);
    if(!free)view.rotateZ((current==='left'?leftView.roll:(model.viewPresets?.[current]?.rollDegrees ?? 0))*DEG);
    view.updateMatrixWorld();
    right.setFromMatrixColumn(view.matrixWorld,0);up.setFromMatrixColumn(view.matrixWorld,1);
    let halfH=.01;
    if(free){
      // The angular radius of the bounding sphere is invariant throughout
      // an orbit, including when a long keyboard turns vertical on screen.
      halfH=radius*range/Math.sqrt(range*range-radius*radius)*Math.max(1,1/aspect);
    }else{
      for(const corner of corners){
        const nearScale=view===ortho?1:range/(range-corner.dot(dir));
        halfH=Math.max(halfH,Math.max(Math.abs(corner.dot(right))/aspect,Math.abs(corner.dot(up)))*nearScale);
      }
    }
    halfH*=1.035;
    view.near=Math.max(.1,range-size.length());view.far=range+size.length();
    if(view===ortho){ortho.left=-halfH*aspect;ortho.right=-ortho.left;ortho.top=halfH;ortho.bottom=-halfH;}
    else{cam.aspect=aspect;cam.fov=2*Math.atan(halfH/range)/DEG;}
    view.updateProjectionMatrix();
  }
  function schedule(){if(!frame&&ready)frame=requestAnimationFrame(draw);}
  function startInteraction(){
    if(!software)return;
    clearTimeout(settleTimer);settleTimer=0;
    if(detailed){detailed=false;updateBuffer();}
  }
  function finishInteraction(){
    if(!software||detailed||settleTimer)return;
    // Defer the single high-resolution still until the last gesture or keystroke.
    settleTimer=setTimeout(()=>{
      settleTimer=0;
      if(!ready||moving.size)return;
      detailed=true;updateBuffer();schedule();
    },320);
  }
  function draw(now){
    frame=0;
    const dt=Math.max(1,Math.min(software?160:45,now-last||16));last=now;
    if(moving.size)renderer.shadowMap.needsUpdate=true;
    for(const k of moving){
      const target=k.held||k.pending||now<k.minimum ? 1 : 0;
      k.pending=false;
      k.depth+=(target-k.depth)*(1-Math.exp(-dt*(target?.077:.043)));
      if(Math.abs(target-k.depth)<.007){k.depth=target;if(k.held||target===0)moving.delete(k);}
      k.obj.position.copy(k.rest).addScaledVector(axis,-travel*k.depth);
      finishKey(k,effect);
    }
    renderer.render(scene,camera());
    window.keycapPetFrame?.(canvas,width,height);
    if(moving.size)schedule();
    else finishInteraction();
  }
  function setView(preset,canRotate=false){
    if(!Object.hasOwn(directions,preset))preset='top';
    if(ready&&current===preset&&free===!!canRotate)return;
    current=preset;free=!!canRotate;
    dir.fromArray(!free&&current==='left'?directions.left:(model.viewPresets?.[current]?.direction ?? directions[current])).normalize();
    pitch=Math.asin(dir.y);yaw=Math.atan2(dir.x,dir.z);
    if(free&&current==='top')orbit(0,0);
    fit();
    const lighting=free?'free':current;
    if(setLighting(lighting))setProbe(lighting);
    canvas.style.cursor=free?'grab':'default';
    schedule();
  }
  function orbit(dx,dy){
    if(!free||!Number.isFinite(dx)||!Number.isFinite(dy))return;
    if(dx||dy)startInteraction();
    const rad=Math.PI/Math.max(150,Math.min(width,height));
    yaw-=dx*rad;
    pitch=THREE.MathUtils.clamp(pitch+dy*rad,-Math.PI/2+.0001,Math.PI/2-.0001);
    dir.set(Math.sin(yaw)*Math.cos(pitch),Math.sin(pitch),Math.cos(yaw)*Math.cos(pitch));
    fit();schedule();
  }
  function updateBuffer(){
    // Hosts provide physical desktop pixels. A standalone browser provides CSS pixels.
    const displayRatio=hosted?1:Math.max(1,devicePixelRatio||1);
    // Supersample both shading and geometry. The cap bounds the extra work on
    // a large screen; at native resolution there is no downscaling penalty.
    const scale=detailed?Math.max(displayRatio,Math.min(2*displayRatio,Math.sqrt(2097152/(width*height)))):displayRatio;
    renderer.setDrawingBufferSize(width,height,scale);
  }
  function resize(w,h){
    if(!Number.isFinite(w)||!Number.isFinite(h)||w<1||h<1)return;
    w=Math.round(w);h=Math.round(h);
    if(w===width&&h===height)return;
    width=w;height=h;updateBuffer();
    fit();schedule();
  }
  function key(code,down){
    const k=byCode.get(code);
    if(!k||k.held===!!down)return;
    startInteraction();k.held=!!down;
    if(down){k.pending=true;k.minimum=performance.now()+64;}
    moving.add(k);schedule();
  }
  function clearKeys(){
    for(const k of byCode.values())if(k.held||k.depth||k.minimum){k.held=false;k.pending=false;k.minimum=0;moving.add(k);}
    schedule();
  }
  const api={
    setView, resize(w,h){hostSized=true;resize(w,h);schedule();}, rotate:orbit,key,clearKeys,
    setBrightness(percent){
      if(!Number.isFinite(percent))return;
      renderer.toneMappingExposure=(model.exposure??.83)*THREE.MathUtils.clamp(percent,50,200)/100;
      schedule();
    },
    setEffect(id){
      if(!['tone','color','opacity'].includes(id)||id===effect)return;
      effect=id;for(const k of byCode.values())finishKey(k,effect);schedule();
    },
  };
  window.pet3d=api;
  let pointer=null;
  canvas.addEventListener('pointerdown',e=>{
    if(!free||e.button!==0||pointer)return;
    pointer={id:e.pointerId,x:e.clientX,y:e.clientY};canvas.setPointerCapture(e.pointerId);
    canvas.style.cursor='grabbing';
  });
  canvas.addEventListener('pointermove',e=>{
    if(pointer?.id!==e.pointerId)return;
    orbit(e.clientX-pointer.x,e.clientY-pointer.y);
    pointer.x=e.clientX;pointer.y=e.clientY;
  });
  canvas.addEventListener('lostpointercapture',()=>{pointer=null;canvas.style.cursor=free?'grab':'default';});
  const hosted=typeof window.keycapPetFrame==='function';
  if(!hosted){
    window.addEventListener('keydown',e=>{if(!e.repeat)key(e.code,true);});
    window.addEventListener('keyup',e=>key(e.code,false));
    window.addEventListener('blur',clearKeys);
  }
  window.addEventListener('resize',()=>{if(!hostSized)resize(innerWidth,innerHeight);});
  canvas.addEventListener('webglcontextlost',e=>{
    e.preventDefault();ready=false;cancelAnimationFrame(frame);frame=0;
    window.keycapPetError?.('WebGL context lost');
  });
  setView('top',false);resize(innerWidth,innerHeight);
  if(typeof __INSPECT__!=='undefined'&&__INSPECT__){
    window.petInspect={THREE,renderer,scene,assembly,byCode,camera,model,select:setView,draw:()=>draw(performance.now())};
  }
  ready=true;schedule();
  window.keycapPetReady?.();
}
