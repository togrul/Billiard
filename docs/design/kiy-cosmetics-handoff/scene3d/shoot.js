const {chromium}=require('playwright');
(async()=>{const q=process.argv[2]||'';const out=process.argv[3]||'render.png';
const b=await chromium.launch({args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader','--ignore-gpu-blocklist']});
const p=await b.newPage({viewport:{width:780,height:1688}});
p.on('console',m=>console.log('C:',m.text()));p.on('pageerror',e=>console.log('E:',e.message));
await p.goto('http://localhost:8765/scene.html?'+q);
await p.waitForFunction(()=>window.__done===true,{timeout:120000});
console.log(JSON.stringify(await p.evaluate(()=>window.__info)));
await p.screenshot({path:out});await b.close();})();
