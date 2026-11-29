const {chromium}=require('playwright');
const ids=['table_klassik_zumrud','table_turnir_mavisi','table_gece_mavisi','table_bordo_klub','table_qum_sehrasi','table_xezer','table_qrafit','table_benovseyi_mexmer','table_mermer_saray','table_neon_gece','table_xalca_sarayi','table_qizil_dovr'];
(async()=>{const b=await chromium.launch({args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader','--ignore-gpu-blocklist']});
for(const id of (process.argv[2]?process.argv[2].split(','):ids)){const p=await b.newPage({viewport:{width:720,height:400}});p.on('pageerror',e=>console.log('E',id,e.message));
await p.goto('http://localhost:8765/table.html?id='+id);await p.waitForFunction(()=>window.__done===true,{timeout:120000});
await p.screenshot({path:'out/'+id+'.png'});await p.close();console.log('ok',id)}
await b.close()})();
