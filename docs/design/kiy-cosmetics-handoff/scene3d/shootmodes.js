const {chromium}=require('playwright');
const jobs=JSON.parse(process.argv[2]);
(async()=>{const b=await chromium.launch({args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader','--ignore-gpu-blocklist']});
for(const [q,w,h,out] of jobs){const p=await b.newPage({viewport:{width:w,height:h}});p.on('pageerror',e=>console.log('E',out,e.message));
await p.goto('http://localhost:8765/table.html?'+q+'&w='+w+'&h='+h);await p.waitForFunction(()=>window.__done===true,{timeout:120000});
await p.screenshot({path:'out/'+out});await p.close();console.log('ok',out)}await b.close()})();
