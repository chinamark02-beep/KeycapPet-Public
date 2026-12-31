import {RectAreaLightUniformsLib} from 'three/addons/lights/RectAreaLightUniformsLib.js';
import {createCloseupEnvironment} from './closeup-light.js';

// Each setup is stationary in the product's coordinate system. The normal
// and free views use the same soft sources throughout their entire orbit.
const presets = {
  top:   {studio:false, env:0.61, turn:0.52, key:0.90, pos:[-190,365,125]},
  typing:{studio:false, env:0.58, turn:0.30, key:0.80, pos:[-210,340,140]},
  front: {studio:false, env:0.54, turn:0.00, key:0.68, pos:[-249,315,12]},
  left:  {studio:false, env:0.65, turn:0.74, key:0.84, pos:[-244,204,125]},
  rear:  {studio:true,  env:0.80, turn:0.62, key:1.92, pos:[-249,315,12]},
  free:  {studio:true,  env:0.73, turn:0.43, key:1.46, pos:[-249,315,12]},
};

function sixPanels(T, renderer) {
  const room=new T.Scene(), plane=new T.PlaneGeometry(1,1);
  room.background=new T.Color().setRGB(.21,.215,.225);
  const sources=[
    [-3.4,6,-2.6,8.7,5.4,4,0xfff9f1],[-7,.8,2.8,3.8,7.5,3.5,0xf4f8ff],
    [1.5,.8,-7,11,1.75,5,0xffffff],[5.3,1,5.5,5,4.5,3.6,0xfff8ef],
    [-2.8,-6.4,2,6.8,4.2,3.3,0xf7f8ff],[6.4,-2.8,-3.3,2.1,6.1,3.2,0xfffaf1],
  ];
  for(const [x,y,z,w,h,power,tint] of sources){
    const material=new T.MeshBasicMaterial({color:new T.Color(tint).multiplyScalar(power),toneMapped:false});
    const card=new T.Mesh(plane,material);
    card.position.set(x,y,z);card.lookAt(0,0,0);card.scale.set(w,h,1);room.add(card);
  }
  const pmrem=new T.PMREMGenerator(renderer), result=pmrem.fromScene(room,.018);
  pmrem.dispose();plane.dispose();room.children.forEach(c=>c.material.dispose());
  return result;
}

export function createPetLighting(T, renderer, scene, boardSize, profiles=presets, makeStudio=sixPanels) {
  const scale=boardSize.x/357;
  const soft=createCloseupEnvironment(T,renderer);
  let studio=null, active='';
  const key=new T.DirectionalLight(0xfff7ed);
  key.castShadow=true;
  key.shadow.mapSize.set(1024,1024);
  const reach=Math.max(boardSize.x,boardSize.z)*.67;
  Object.assign(key.shadow.camera,{left:-reach,right:reach,top:reach,bottom:-reach,near:70*scale,far:820*scale});
  key.shadow.camera.updateProjectionMatrix();
  key.shadow.normalBias=.10*scale;
  key.shadow.bias=-.00012;
  key.target.position.set(0,9*scale,0);
  scene.add(key,key.target);
  RectAreaLightUniformsLib.init();
  const fill=new T.Group();
  for(const [color,power,w,h,pos,target] of [
    [0xfffbf4,3,220,117,[103,85,177],[34,12,6]],
    [0xf4f7ff,4.3,270,65,[-85,46,-157],[-14,14,-44]],
    [0xfff9f1,2.4,243,121,[24,-128,49],[0,1,0]],
  ]){
    const lamp=new T.RectAreaLight(color,power,w*scale,h*scale);
    lamp.position.fromArray(pos).multiplyScalar(scale);
    lamp.lookAt(new T.Vector3(...target).multiplyScalar(scale));fill.add(lamp);
  }
  scene.add(fill);
  return function setLighting(id){
    if(id===active)return false;
    active=id;
    const p=profiles[id] || presets[id];
    if(p.studio&&!studio)studio=makeStudio(T,renderer);
    scene.environment=(p.studio?studio:soft).texture;
    scene.environmentRotation.y=p.turn;
    scene.environmentIntensity=p.env;
    fill.visible=p.studio || !!p.panels;
    if(p.panels) fill.children.forEach((source,i)=>{source.intensity=p.panels[i];});
    key.intensity=p.key;
    key.position.fromArray(p.pos).multiplyScalar(scale);
    renderer.shadowMap.needsUpdate=true;
    return true;
  };
}

// Real reflected colours come from the assembled model around the key. Local
// light probes are small and cached by preset; key travel reuses their PMREM.
export function createKeyProbe(T, scene, renderer, key) {
  if(!key)return ()=>{};
  const cache=new Map();
  const materials=new Set();
  key.obj.traverse(n=>{if(n.isMesh)for(const m of [].concat(n.material))materials.add(m);});
  const bounds=new T.Box3().setFromObject(key.obj,true);
  const origin=bounds.getCenter(new T.Vector3());
  const deckPoint=key.obj.getWorldPosition(new T.Vector3());
  const deckNormal=new T.Vector3(0,1,0).transformDirection(key.obj.matrixWorld);
  deckPoint.addScaledVector(deckNormal,1.45);
  for(const mat of materials){
    // A single point probe treats nearby neighbours as infinitely distant.
    // Correct downward rays against the physical keyboard deck so the lower
    // skirt and the crown see the nearby red case at different angles.
    mat.onBeforeCompile=shader=>{
      Object.assign(shader.uniforms,{probeOrigin:{value:origin},deckPoint:{value:deckPoint},deckNormal:{value:deckNormal}});
      shader.vertexShader='varying vec3 goldWorld;\n'+shader.vertexShader.replace(
        '#include <worldpos_vertex>','#include <worldpos_vertex>\ngoldWorld=worldPosition.xyz;');
      const chunk=T.ShaderChunk.envmap_physical_pars_fragment.replace(
        'reflectVec = inverseTransformDirection( reflectVec, viewMatrix );',
        `reflectVec = inverseTransformDirection( reflectVec, viewMatrix );
        float down = -dot(reflectVec, deckNormal);
        if (down > 0.001) {
          float t = dot(goldWorld - deckPoint, deckNormal) / down;
          if (t > 0.0 && t < 60.0) {
            vec3 projected = goldWorld + t * reflectVec - probeOrigin;
            float weight = smoothstep(0.02,0.20,down) * (1.0 - smoothstep(28.0,60.0,t));
            reflectVec = normalize(mix(reflectVec,normalize(projected),weight));
          }
        }`);
      shader.fragmentShader='varying vec3 goldWorld; uniform vec3 probeOrigin,deckPoint,deckNormal;\n'+
        shader.fragmentShader.replace('#include <envmap_physical_pars_fragment>',chunk);
    };
    mat.customProgramCacheKey=()=>'gold-deck-reflection';
  }
  return function applyProbe(id){
    if(!cache.has(id)){
      const target=new T.WebGLCubeRenderTarget(64,{type:T.HalfFloatType});
      const cam=new T.CubeCamera(.5,1700,target);
      cam.position.copy(origin);
      const priorBg=scene.background;
      const priorRotation=scene.backgroundRotation.clone();
      const priorIntensity=scene.backgroundIntensity;
      const priorVisible=key.obj.visible;
      const pmrem=new T.PMREMGenerator(renderer);
      try{
        key.obj.visible=false;
        scene.background=scene.environment;
        scene.backgroundRotation.copy(scene.environmentRotation);
        scene.backgroundIntensity=scene.environmentIntensity;
        cam.update(renderer,scene);
        cache.set(id,pmrem.fromCubemap(target.texture));
      }finally{
        key.obj.visible=priorVisible;
        scene.background=priorBg;
        scene.backgroundRotation.copy(priorRotation);
        scene.backgroundIntensity=priorIntensity;
        renderer.shadowMap.needsUpdate=true;
        target.dispose();pmrem.dispose();
      }
    }
    for(const m of materials){
      m.envMap=cache.get(id).texture;
      m.envMapIntensity=1;
      m.needsUpdate=true;
    }
  };
}
