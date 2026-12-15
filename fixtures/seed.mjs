// Run from the repository root with Playwright Core and Chrome installed.
import {chromium} from 'playwright-core'
import fs from 'node:fs'
import assert from 'node:assert/strict'
const base='http://127.0.0.1:5210'
const login = fs.readFileSync(process.env.LOCALAPPDATA+'/AgenticRAG-hub/accounts.txt','utf8')
const browser = await chromium.launch({channel:'chrome',headless:true})
const seed = process.argv.includes('--seed')
const verify = process.argv.includes('--verify')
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
 const get=async path=>(await call(path)).json()
 const upload=(topic,name,bytes)=>call('admin/files/'+topic+'?name='+encodeURIComponent(name),bytes)
 await signIn('anna')
 if(seed){
   const catalog=await get('admin/catalog')
   if(catalog.slots.includes('bank-01')) await call('admin/users',{action:'bank',topic:'bank-01',title:'Cedar Bank'})
   else assert.ok(catalog.topics.some(t=>t.id==='bank-01' && t.title==='Cedar Bank'),'Service already allocated to a different bank')
   const users=await get('admin/users')
   const owner=users.find(u=>u.email==='anna.volkova@example.com')
   if(!owner.grants.includes('bank-01'))await call('admin/users',{action:'grant',id:owner.id,topic:'bank-01',allow:true})
   const staff=[
    ['Maya','Chen','Delivery Lead',2],['Omar','Haddad','Account Director',1],['Nora','Berg','Learning Lead',7],
    ['Leo','Park','Data Scientist',4],['Sofia','Reyes','Product Designer',3],['Amir','Khan','Site Reliability Engineer',5],
    ['Mina','Tan','Business Analyst',4],['Daniel','Brooks','Finance Partner',1],['Zara','Ali','Project Coordinator',3],
    ['Luca','Rossi','Solutions Architect',2],['Iris','Costa','QA Analyst',6],['Arjun','Rao','Developer',5],
    ['Grace','Morgan','Research Lead',4],['Evan','Kim','Data Engineer',4],['Aisha','Saleh','Recruiter',7],['Eva','Meyer','Content Designer',3]]
   for(const [firstName,lastName,jobTitle,managerId] of staff){
     const email=(firstName+'.'+lastName+'@example.com').toLowerCase()
     if(!users.some(u=>u.email===email))await call('admin/users',{action:'create',firstName,lastName,email,jobTitle,managerId})
   }
   console.log('Directory size:',(await get('admin/users')).length)
   for(const topic of ['hr','policy','bank-zpb','bank-01']){
     const files=await get('files/'+topic)
     for(const name of fs.readdirSync('fixtures/'+topic)){
       if(!/\.(pdf|docx|xlsx)$/i.test(name)||files.some(f=>f.name.toLowerCase()===name.toLowerCase()))continue
       const result=await upload(topic,name,fs.readFileSync('fixtures/'+topic+'/'+name))
       console.log(topic,name,await result.json())
     }
   }
 }
 if(verify){
   for(const [topic,question,expected,locator] of [
     ['hr','What is the home office equipment reimbursement cap?',/1,?750/,'Page 2'],
     ['policy','How early should I request an interpreter for a client workshop?',/seven|7/i,'Paragraph'],
     ['bank-zpb','When is the Aurora launch date at ZhopPromBank?',/2027-03-18|March 18|18 March/i,'Milestones'],
     ['bank-01','When is the Aurora launch date at Cedar Bank?',/2027-06-22|June 22|22 June/i,'Milestones']
   ]){
     const result=await (await call('ask',{question,topic})).json()
     console.log(topic,result.answer,result.sources)
     assert.match(result.answer,expected)
     const idx=result.sources.findIndex(s=>s.includes(locator))
     assert.ok(idx>=0)
     const src=await call('files/'+topic+'/'+result.links[idx].split('#')[0])
     if(locator.startsWith('Page')) {
       assert.ok(result.links[idx].endsWith('#page=2'))
       assert.ok((await src.body()).toString('ascii',0,4)==='%PDF')
     } else assert.ok((await src.text()).includes(locator))
   }
   const sample=fs.readFileSync('fixtures/hr/Training calendar.xlsx')
   const name='temporary-'+crypto.randomUUID()+'.xlsx'
   const first=await (await upload('hr',name,sample)).json()
   const second=await (await upload('hr',name,sample)).json()
   assert.equal(second.version,2)
   await call('files/hr/'+first.id,null,'GET',404)
   await call('admin/files/hr/'+second.id,null,'DELETE')
   await call('files/hr/'+second.id,null,'GET',404)
   const bank=(await get('files/bank-01'))[0]
   await p.getByTitle('Sign out').click()
   await p.getByText('Sign in with Keycloak').waitFor()
   await signIn('ivan')
   await call('files/bank-01/'+bank.id,null,'GET',403)
   await call('admin/files/hr?name=test.xlsx',sample,'POST',403)
   console.log('Citations, replacement, deletion and access tests passed.')
 }
} finally { await browser.close() }
