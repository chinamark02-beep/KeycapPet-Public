// Usage: node capture.cjs scene-inspect.html raw/model/baked aux/model [typing,top,...]
const fs=require('node:fs'),path=require('node:path');
const {execFileSync}=require('node:child_process');
const {pathToFileURL}=require('node:url');
const {chromium}=require('playwright-core');
const setup=require('./scene.cjs');
const leftView=require('../left-view.json');
function verifyLeftCamera(meta){
  // Compare all three measured angles, including roll around the viewing axis.
  const a=meta.worldMatrix, deg=180/Math.PI;
  const az=Math.atan2(a[8],a[10]);
  const measured={azimuth:az*deg,elevation:Math.asin(a[9])*deg,
    roll:Math.atan2(a[1],a[5])*deg};
  if(!meta.perspective||Object.keys(measured).some(k=>!Number.isFinite(measured[k])||Math.abs(measured[k]-leftView[k])>1e-5))
    throw Error('Left view does not match Kick75: '+JSON.stringify(measured));
}
const [file,out,aux,selected]=process.argv.slice(2);
if(!file||!out||!aux)throw Error('Specify input HTML, sprite directory and auxiliary directory.');
const views=(selected||'typing,top,front,left,rear').split(',');
if(views.some(v=>!['typing','top','front','left','rear'].includes(v)))throw Error('Unknown view');
function png(name,data){fs.writeFileSync(name,Buffer.from(data,'base64'));}
async function main(){
  const exe=process.env.KEYCAPPET_BROWSER||[
    path.join(process.env['ProgramFiles(x86)']||'','Microsoft/Edge/Application/msedge.exe'),
    path.join(process.env.ProgramFiles||'','Google/Chrome/Application/chrome.exe'),
  ].find(f=>fs.existsSync(f));
  if(!exe)throw Error('Set KEYCAPPET_BROWSER to the path to Edge or Chromium.');
  const browser=await chromium.launch({executablePath:exe,headless:true,args:['--disable-background-networking','--no-first-run']});
  try{
    for(const view of views){
      const dest=path.join(out,view), extra=path.join(aux,view);
      fs.mkdirSync(dest,{recursive:true});fs.mkdirSync(extra,{recursive:true});
      const page=await browser.newPage({offline:true,viewport:{width:1680,height:720}});
      const errors=[];page.on('pageerror',e=>errors.push(e.message));
      await page.addInitScript(()=>{window.keycapPetFrame=()=>{};window.keycapPetReady=()=>window.ready=true;});
      await page.goto(pathToFileURL(path.resolve(file)).href);
      await page.waitForFunction(()=>window.ready&&window.petInspect,null,{timeout:120000});
      const meta=await page.evaluate(setup,{width:1680,height:720,view});
      if(view==='left')verifyLeftCamera(meta);
      fs.writeFileSync(path.join(extra,'geometry.json'),JSON.stringify(meta));
      for(const kind of ['rest','ids','normal','depth','case']){
        const data=await page.evaluate(s=>packBaker.image(s),kind);
        png(path.join(kind==='case'?dest:extra,kind+'.png'),data);
      }
      const plate=await page.evaluate(()=>packBaker.plateTransfer());
      if(plate)png(path.join(extra,'plate-transfer.png'),plate);
      if(view==='front'){
        const transfer=await page.evaluate(()=>packBaker.kick75FrontTransfer());
        if(transfer)png(path.join(extra,'material-transfer.png'),transfer);
      }
      for(let step=0;step<=6;step++)await page.evaluate(s=>packBaker.sprites(s),step);
      const {atlas,json}=await page.evaluate(()=>packBaker.pack());
      if(view==='left')json.leftView=leftView;
      png(path.join(dest,'atlas.png'),atlas);
      fs.writeFileSync(path.join(dest,'view.json'),JSON.stringify(json));
      execFileSync(process.env.PYTHON||'python',[path.join(__dirname,'order.py'),dest,extra]);
      if(errors.length)throw Error(errors.join('\n'));
      console.log(path.resolve(dest),json.keys.length,'positions,',json.keys.filter(k=>k.frames.length).length,'visible');
      await page.close();
    }
  }finally{await browser.close();}
}
main().catch(e=>{console.error(e);process.exitCode=1;});
