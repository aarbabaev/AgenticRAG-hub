// Run from the repository root with Playwright Core and Chrome installed.
import {chromium} from 'playwright-core'
import fs from 'node:fs'
import assert from 'node:assert/strict'
const base='http://127.0.0.1:5210'
const login = fs.readFileSync(process.env.LOCALAPPDATA+'/AgenticRAG-hub/accounts.txt','utf8')
const browser = await chromium.launch({channel:'chrome',headless:true})
try {
 const p=await browser.newPage()
 p.setDefaultTimeout(15000)
 async function signIn(user){
   await p.goto(base)
   await p.getByText('Sign in with Keycloak').click()
   await p.locator('#username').fill(user)
   await p.locator('#password').fill(login.split(/\r?\n/).find(x=>x.startsWith(user+' = ')).split(' = ')[1])
   await p.locator('#kc-login').click()
   await p.getByText('New chat').waitFor()
 }
 async function call(path,data,method=data?'POST':'GET',status=200) {
   const response=await p.request.fetch(base+'/api/'+path,{data,method,timeout:180000,maxRedirects:0,
     headers:Buffer.isBuffer(data)?{'Content-Type':'application/octet-stream'}:{}})
   if(response.status()!==status) throw Error(path+' '+response.status()+' '+(await response.text()).slice(0,150))
   return response
 }
 await signIn('anna')
 const cases=JSON.parse(fs.readFileSync('fixtures/questions.json'))
 const rows=[]
 const output=process.argv[2] || 'fixtures/last-run.json'
 const started=Date.now()
 for(const [expected,question,pattern] of cases){
   const before=Date.now()
   let answer='',topics=[],status=0
   try{
     const response=await p.request.post(base+'/api/ask',{data:{question},timeout:180000})
     status=response.status()
     const data=await response.json()
     answer=data.answer||''
     topics=data.topics||[]
   }catch{}
   const route=topics.sort().join(',')===expected.split(',').sort().join(',')
   const correct=route && new RegExp(pattern,'is').test(answer)
   rows.push({question,expected,pattern,status,route,correct,topics,ms:Date.now()-before,answer})
   if(!correct)console.log(question,topics,answer.slice(0,190))
   if(rows.length%10===0)console.log('Completed',rows.length)
   fs.writeFileSync(output,JSON.stringify(rows,null,2))
 }
 console.log({total:rows.length,correct:rows.filter(r=>r.correct).length,routed:rows.filter(r=>r.route).length,
   p95:rows.map(r=>r.ms).sort((a,b)=>a-b)[Math.ceil(rows.length*.95)-1],seconds:(Date.now()-started)/1000})
 if(rows.some(r=>!r.correct))process.exitCode=1
}finally{await browser.close()}
