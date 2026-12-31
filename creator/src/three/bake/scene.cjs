// Invoked inside an offline authoring browser. The application consumes only PNG and JSON.
module.exports = function setupBaker({width:W,height:H,view:pose}) {
  const {THREE:T,scene,assembly,byCode,model,renderer:r,camera} = window.petInspect;
  pet3d.resize(W,H); pet3d.setView(pose,false);
  r.setDrawingBufferSize(W,H,1.5);
  scene.updateMatrixWorld(true);
  const cam=camera(), canvas=document.createElement('canvas');
  canvas.width=W; canvas.height=H;
  const ctx=canvas.getContext('2d',{willReadFrequently:true});
  ctx.imageSmoothingEnabled=true; ctx.imageSmoothingQuality='high';
  const meshKey=new Map(), colors={}, caseMeshes=[];
  const flat=new Map(), original=new Map(), drawOrder=new Map();
  const mkColor=i=>((i*97)%251+2)*65536+((i*67)%251+2)*256+((i*139)%251+2);
  byCode.forEach(({obj},code)=>{
    const col=mkColor(Object.keys(colors).length+1);
    colors[col.toString(16).padStart(6,'0')]=code;
    const mat=new T.MeshBasicMaterial({color:col,toneMapped:false});
    obj.traverse(o=>{if(o.isMesh){meshKey.set(o,code);flat.set(o,mat);}});
  });
  const caseId=0xe0e0e0, caseFlat=new T.MeshBasicMaterial({color:caseId,toneMapped:false});
  colors['e0e0e0']='case';
  const block=new T.MeshBasicMaterial({colorWrite:false,depthWrite:true,side:T.DoubleSide});
  assembly.traverse(o=>{
    if(!o.isMesh)return;
    original.set(o,o.material);drawOrder.set(o,o.renderOrder);
    if(!meshKey.has(o)){caseMeshes.push(o);flat.set(o,caseFlat);}
  });
  const transmits=caseMeshes.some(o=>[].concat(original.get(o)).some(m=>m.transmission>0));
  const border=transmits?8:3;
  const reset=()=>{
    byCode.forEach(k=>{k.obj.visible=true;k.obj.position.copy(k.rest);});
    original.forEach((m,o)=>{o.visible=true;o.material=m;o.renderOrder=drawOrder.get(o);});
    scene.updateMatrixWorld(true);
  };
  function draw(){
    r.render(scene,cam);ctx.clearRect(0,0,W,H);ctx.drawImage(r.domElement,0,0,W,H);
  }
  function move(key,step){key.obj.position.copy(key.rest).addScaledVector(model.pressAxis,-step*model.travel/6);}
  function project(vec){return [(vec.x*.5+.5)*W,(.5-vec.y*.5)*H];}
  const table=[];
  for(const [code,k] of byCode){
    const box=new T.Box3().setFromObject(k.obj,true), center=box.getCenter(new T.Vector3());
    const d=-center.clone().applyMatrix4(cam.matrixWorldInverse).z;
    const center0=project(center.clone().project(cam));
    let x=W,y=H,right=0,bottom=0, center1;
    const basis=k.obj.parent.matrixWorld;
    const worldDelta=model.pressAxis.clone().multiplyScalar(-model.travel);
    const transformed=worldDelta.clone().applyMatrix4(basis).sub(new T.Vector3().applyMatrix4(basis));
    center1=project(center.add(transformed).project(cam));
    for(const stage of [0,6]){
      move(k,stage);k.obj.updateMatrixWorld(true);
      const vector=new T.Vector3();
      k.obj.traverse(o=>{
        if(!o.isMesh)return;
        const positions=o.geometry.attributes.position;
        for(let i=0;i<positions.count;i++){
          vector.fromBufferAttribute(positions,i).applyMatrix4(o.matrixWorld).project(cam);
          const [a,b]=project(vector);
          x=Math.min(x,a);y=Math.min(y,b);right=Math.max(right,a);bottom=Math.max(bottom,b);
        }
      });
    }
    move(k,0);k.obj.updateMatrixWorld(true);
    const rect=[Math.max(0,Math.floor(x)-border),Math.max(0,Math.floor(y)-border),Math.min(W,Math.ceil(right)+border),Math.min(H,Math.ceil(bottom)+border)];
    table.push({code,depth:d,center0,center1,rect,finish:k.obj.userData.finish||'',frames:[]});
  }
  table.sort((a,b)=>b.depth-a.depth||a.code.localeCompare(b.code));
  const intersects=(a,b)=>a[0]<b[2]&&a[2]>b[0]&&a[1]<b[3]&&a[3]>b[1];
  const batches=[];
  for(const item of table){
    let batch=batches.find(group=>group.every(other=>!intersects(other.rect,item.rect)));
    if(!batch){batch=[];batches.push(batch);}
    batch.push(item);
  }
  const worldBox=new T.Box3().setFromObject(assembly,true), depths=[];
  for(const x of [worldBox.min.x,worldBox.max.x])
    for(const y of [worldBox.min.y,worldBox.max.y])
      for(const z of [worldBox.min.z,worldBox.max.z])depths.push(-new T.Vector3(x,y,z).applyMatrix4(cam.matrixWorldInverse).z);
  const lo=Math.floor(Math.min(...depths))-2,hi=Math.ceil(Math.max(...depths))+2;
  const meta={width:W,height:H,view:pose,colors,depthRange:[lo,hi],
    viewMatrix:cam.matrixWorldInverse.toArray(),worldMatrix:cam.matrixWorld.toArray(),
    projection:cam.projectionMatrix.toArray(),perspective:!!cam.isPerspectiveCamera,
    travel:model.travel,pressAxis:model.pressAxis.toArray(),assemblyMatrix:assembly.matrixWorld.toArray(),
    keys:table.map(({code,depth,center0,center1,rect,finish})=>({code,depth,center0,center1,rect,finish}))};
  const png=()=>canvas.toDataURL('image/png').split(',')[1];
  const target=new T.WebGLRenderTarget(W,H,{type:T.UnsignedByteType});
  const common={toneMapped:false,vertexShader:`varying vec3 n; varying float d;
    void main(){vec4 v=modelViewMatrix*vec4(position,1.);d=-v.z;n=normalMatrix*normal;gl_Position=projectionMatrix*v;}`};
  const dep=new T.ShaderMaterial({...common,uniforms:{a:{value:lo},b:{value:hi}},
    fragmentShader:`precision highp float; uniform float a,b; varying float d;
    void main(){float v=floor(clamp((d-a)/(b-a),0.,1.)*65535.+.5);
    gl_FragColor=vec4(floor(v/256.),mod(v,256.),0.,255.)/255.;}`});
  const norm=new T.ShaderMaterial({...common,fragmentShader:`varying vec3 n;
    void main(){gl_FragColor=vec4(normalize(n)*.5+.5,1.);}`});
  function kick75FrontTransfer(){
    const weights=new Map([
      ['Clear PC · rolled outer rail',-1],['Clear PC · upper skin',.82],
      ['Grey switch well',.98],['Internal moulded struts',.84],['Clear PC · mould ribs and bosses',.65],
      ['Pale PC perimeter carrier',.46],['Lightly scattering PC at end support',.46],
      ['Green moulded corner insert',.12],['Slightly frosted skin over recessed fastener',.60],
      ['Shadowed PC return inside long optical slot',.28],['Polished return at inner channel mouth',.52]
    ]);
    if(!caseMeshes.some(o=>[].concat(original.get(o)).some(m=>m.name==='Clear PC · rolled outer rail')))return null;
    const inverse=assembly.matrixWorld.clone().invert();
    const passes=new Map();
    function transfer(material){
      const weight=weights.get(material.name)??0;
      if(!passes.has(weight))passes.set(weight,new T.ShaderMaterial({
        side:T.DoubleSide,toneMapped:false,uniforms:{weight:{value:weight},inverseAssembly:{value:inverse}},
        vertexShader:`uniform mat4 inverseAssembly; varying vec3 p;
          void main(){vec4 world=modelMatrix*vec4(position,1.);p=(inverseAssembly*world).xyz;
            gl_Position=projectionMatrix*viewMatrix*world;}`,
        fragmentShader:`uniform float weight; varying vec3 p;
          void main(){float e=weight;
            if(weight<0.){float drop=1.52+.0087*p.z-p.y;
              e=.25+.69*exp(-.5*pow((drop-3.25)/1.95,2.))+.16*exp(-.5*pow((drop-7.2)/.60,2.));}
            gl_FragColor=vec4(vec3(clamp(e,0.,1.)),1.);}`
      }));
      return passes.get(weight);
    }
    reset();byCode.forEach(k=>{k.obj.visible=false;});
    for(const o of caseMeshes){
      const m=original.get(o);o.material=Array.isArray(m)?m.map(transfer):transfer(m);o.renderOrder=0;
    }
    draw();const result=png();reset();passes.forEach(m=>m.dispose());
    return result;
  }
  // A board can identify the fixed light guides visible through its machining.
  // Render the entire bare shell so that every opaque wall still writes depth.
  function plateTransfer(){
    if(!caseMeshes.some(o=>o.userData.lightTransfer>0))return null;
    reset();
    byCode.forEach(k=>{k.obj.visible=false;});
    const materials=new Map();
    for(const mesh of caseMeshes){
      const value=Math.round(255*Math.max(0,Math.min(1,mesh.userData.lightTransfer||0)));
      if(!materials.has(value)){
        materials.set(value,new T.MeshBasicMaterial({color:value*0x010101,toneMapped:false,side:T.DoubleSide}));
      }
      mesh.material=materials.get(value);
    }
    draw();
    const result=png();
    reset();
    materials.forEach(m=>m.dispose());
    return result;
  }
  // Keep full-scene resting occlusion in the shadow map as sprite groups are isolated.
  reset();r.shadowMap.needsUpdate=true;draw();
  let casePixels;
  function image(kind){
    reset();
    if(kind==='case')byCode.forEach(k=>{k.obj.visible=false;});
    if(kind==='ids')flat.forEach((m,o)=>o.material=m);
    if(kind==='normal'||kind==='depth'){
      scene.overrideMaterial=kind==='normal'?norm:dep;
      r.setRenderTarget(target);r.render(scene,cam);
      const buf=new Uint8Array(W*H*4);r.readRenderTargetPixels(target,0,0,W,H,buf);
      r.setRenderTarget(null);scene.overrideMaterial=null;
      const img=ctx.createImageData(W,H);
      for(let row=0;row<H;row++)img.data.set(buf.subarray((H-1-row)*W*4,(H-row)*W*4),row*W*4);
      ctx.putImageData(img,0,0);
    }else draw();
    if(kind==='case')casePixels=ctx.getImageData(0,0,W,H).data;
    return png();
  }
  const isTranslucent=o=>[].concat(original.get(o)).every(m=>(m.transparent||m.transmission>0)&&!m.depthWrite);
  // Transmissive caps need the actual switch housings in the refraction pass.
  // A depth-only case cannot supply their colour to the transmission buffer.
  const refractingKeys=Array.from(meshKey.keys()).some(o=>
    [].concat(original.get(o)).some(m=>m.transmission>0));
  const measureWithCase=pose==='rear'||caseMeshes.some(isTranslucent)||refractingKeys;
  const images=[];
  function sprites(step){
    reset();
    byCode.forEach(k=>{move(k,step);k.obj.visible=false;});
    for(const o of caseMeshes){
      // A transparent plastic fascia does not completely hide a cap behind it.
      if(isTranslucent(o)){o.visible=false;continue;}
      o.material=block; o.renderOrder=-100;
    }
    for(const batch of batches){
      for(const item of batch)byCode.get(item.code).obj.visible=true;
      draw();
      // Rims partly cover antialiased silhouettes in the rear view. A clear
      // fascia also transmits light from caps behind it in the other views.
      let coverage;
      if(measureWithCase){
        coverage=ctx.getImageData(0,0,W,H).data;
        for(const o of caseMeshes){o.visible=true;o.material=original.get(o);o.renderOrder=drawOrder.get(o);}
        draw();
        for(const o of caseMeshes){
          o.visible=!isTranslucent(o);
          o.material=block;o.renderOrder=-100;
        }
      }
      for(const item of batch){
        byCode.get(item.code).obj.visible=false;
        const [x,y,r,b]=item.rect,w=r-x,h=b-y;
        const crop=ctx.getImageData(x,y,w,h),d=crop.data;
        if(coverage){
          for(let j=0;j<h;j++)for(let i=0;i<w;i++){
            const cell=(j*w+i)*4,screen=((y+j)*W+x+i)*4;
            const b=casePixels[screen+3]/255,f=d[cell+3]/255;
            const mask=coverage[screen+3]/255;
            let a=b<.995?Math.max(0,Math.min(1,(f-b)/(1-b))):mask;
            // Refraction may displace the image of a key beyond its opaque
            // silhouette on an already opaque shell pixel. Recover the least
            // additional alpha capable of producing the measured RGB change.
            if(transmits&&b>=.995){
              for(let c=0;c<3;c++){
                const before=casePixels[screen+c],change=d[cell+c]-before;
                if(change>0)a=Math.max(a,change/(255-before));
                if(change<0)a=Math.max(a,-change/before);
              }
            }
            if(a<1/255){d[cell+3]=0;continue;}
            for(let c=0;c<3;c++)
              d[cell+c]=(d[cell+c]*f-casePixels[screen+c]*b*(1-a))/a;
            d[cell+3]=255*a;
          }
          ctx.putImageData(crop,x,y);
        }
        let x0=w,y0=h,x1=-1,y1=-1;
        for(let j=0;j<h;j++)for(let i=0;i<w;i++)if(d[(j*w+i)*4+3]>0){
          x0=Math.min(x0,i);x1=Math.max(x1,i);y0=Math.min(y0,j);y1=Math.max(y1,j);
        }
        if(x1<x0){item.frames[step]=null;continue;}
        const sprite=document.createElement('canvas');
        sprite.width=x1-x0+1;sprite.height=y1-y0+1;
        sprite.getContext('2d').drawImage(canvas,x+x0,y+y0,sprite.width,sprite.height,0,0,sprite.width,sprite.height);
        const rec={sprite,x:x+x0,y:y+y0};
        images.push(rec);item.frames[step]=rec;
      }
    }
    for(const o of caseMeshes)o.renderOrder=drawOrder.get(o);
  }
  function pack(){
    images.sort((a,b)=>b.sprite.height-a.sprite.height);
    const aw=2048;let x=1,y=1,line=0;
    for(const it of images){
      const w=it.sprite.width,h=it.sprite.height;
      if(x+w+1>aw){x=1;y+=line+2;line=0;}
      it.sx=x; it.sy=y;
      x+=w+2;line=Math.max(line,h);
    }
    const atlas=document.createElement('canvas');
    atlas.width=aw;atlas.height=y+line+1;
    const g=atlas.getContext('2d');
    for(const it of images)g.drawImage(it.sprite,it.sx,it.sy);
    // Frame 0 and the fully compressed frame can have different visibility
    // behind the case. A transparent pixel at (0,0) encodes a missing step.
    const keys=table.map(({code,frames})=>({code,frames:frames.some(Boolean)?frames.map(
      it=>it?[it.sx,it.sy,it.sprite.width,it.sprite.height,it.x,it.y]:[0,0,1,1,0,0]):[]}));
    return {atlas:atlas.toDataURL('image/png').split(',')[1],json:{version:1,width:W,height:H,keys}};
  }
  window.packBaker={image,sprites,pack,kick75FrontTransfer,plateTransfer};
  return meta;
};
