import { chromium } from 'playwright-core';
const base='http://localhost:4200';
const browser=await chromium.launch({executablePath:'/opt/pw-browsers/chromium-1243/chrome-linux64/chrome',args:['--no-sandbox']});
const ctx=await browser.newContext({viewport:{width:1440,height:900}});
const page=await ctx.newPage();
let bad=[],cons=[];
page.on('response',r=>{const u=r.url();if(u.includes('/api/')&&r.status()>=400)bad.push(`${r.status()} ${r.request().method()} ${u.replace(base,'')}`)});
page.on('console',m=>{if(m.type()==='error')cons.push(m.text().slice(0,160))});
page.on('pageerror',e=>cons.push('PAGEERROR '+String(e).slice(0,160)));
const results=[];
const step=async(name,fn)=>{bad=[];cons=[];let ok=true,err='';try{await fn()}catch(e){ok=false;err=String(e).split('\n')[0].slice(0,200)}results.push({name,ok,err,apiErrors:[...new Set(bad)].slice(0,5),console:[...new Set(cons)].slice(0,3)})};
await step('login',async()=>{
  await page.goto(base+'/login',{waitUntil:'networkidle',timeout:120000});
  await page.fill('input[type=email]','alex.morgan@brightwater.example');
  await page.fill('input[type=password]','test123456');
  await page.click('button[type=submit]');
  await page.waitForURL(u=>!u.pathname.startsWith('/login'),{timeout:60000});
  await page.waitForLoadState('networkidle');
});
const routes=['desk','clients','submittals','queues','calendar','hotlists','board','refer','analytics','credential-expiries','assignments/timeline','assignments/ending-soon','ghosted','approvals','comparable-positions','candidates','jobs','admin'];
for(const r of routes){
  await step('route /'+r,async()=>{
    await page.goto(`${base}/${r}`,{waitUntil:'networkidle',timeout:90000});
    if(page.url().includes('/login')) throw new Error('redirected to login');
    const txt=(await page.innerText('body')).trim();
    if(txt.length<80) throw new Error('page nearly empty ('+txt.length+' chars)');
  });
}
await step('candidates: open first candidate',async()=>{
  await page.goto(base+'/candidates',{waitUntil:'networkidle',timeout:90000});
  const link=page.locator('a[href^="/candidates/"]').first();
  await link.click({timeout:15000});await page.waitForURL(/\/candidates\/[0-9a-f-]{36}/,{timeout:15000});await page.waitForLoadState('networkidle');
});
await step('jobs: open first job',async()=>{
  await page.goto(base+'/jobs',{waitUntil:'networkidle',timeout:90000});
  const hrefs=await page.locator('a[href^="/jobs/"]').evaluateAll(a=>a.map(x=>x.getAttribute('href')));
  const guid=hrefs.find(h=>/^\/jobs\/[0-9a-f-]{36}\/edit$/.test(h));
  if(!guid) throw new Error('no job detail links; hrefs: '+hrefs.slice(0,4).join(','));
  const link=page.locator(`a[href="${guid}"]`).first();
  await link.click({timeout:15000});await page.waitForURL(/\/jobs\/[0-9a-f-]{36}\/edit/,{timeout:15000});await page.waitForLoadState('networkidle');
});
await step('board: loads columns',async()=>{
  await page.goto(base+'/board',{waitUntil:'networkidle',timeout:90000});
  const n=await page.locator('[class*=column],[class*=lane],[class*=stage]').count();
  if(n<2) throw new Error('board columns found: '+n);
});
await step('logout/relogin guard',async()=>{
  await ctx.clearCookies();await page.evaluate(()=>{localStorage.clear();sessionStorage.clear()});
  await page.goto(base+'/desk',{waitUntil:'networkidle',timeout:60000});
  if(!page.url().includes('/login')) throw new Error('not redirected to login when signed out: '+page.url());
});
await browser.close();
const pass=results.filter(r=>r.ok).length;
console.log(JSON.stringify({pass,total:results.length,results},null,1));
