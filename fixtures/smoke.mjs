import {chromium} from 'playwright-core'
import assert from 'node:assert/strict'
import fs from 'node:fs'

const guest = 'http://127.0.0.1:5218'
const local = 'http://127.0.0.1:5210'
const browser = await chromium.launch({channel:'chrome'})
try {
  const a = await browser.newPage({colorScheme:'light',viewport:{width:390,height:844}})
  const b = await browser.newPage()
  const theme = a.getByLabel('Theme',{exact:true})
  const background = () => a.evaluate(()=>getComputedStyle(document.documentElement).backgroundColor)
  await a.goto(guest)
  await theme.waitFor()
  assert.equal(await theme.inputValue(),'system')
  const light = await background()
  await a.emulateMedia({colorScheme:'dark'})
  const dark = await background()
  assert.notEqual(light,dark)
  await theme.selectOption('light')
  assert.equal(await background(),light)
  await theme.selectOption('dark')
  await a.reload()
  await theme.waitFor()
  assert.equal(await theme.inputValue(),'dark')
  assert.equal(await background(),dark)
  assert.ok(await a.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
  await b.goto(guest)
  const post = (p,path,data) => p.request.post(guest+path,{headers:{Origin:guest},data})
  assert.equal((await post(a,'/guest',{username:'guest',password:'invalid'})).status(),400)
  for(const p of [a,b]){
    await p.getByRole('button',{name:'Enter demo'}).click()
    await p.getByLabel('Question').waitFor()
    assert.equal(await p.getByText('Debug Mode').count(),0)
    assert.equal((await p.request.get(guest+'/api/admin/users')).status(),403)
    assert.equal((await post(p,'/api/ask',{question:'Who is the admin?',debug:true})).status(),403)
  }
  const result = await (await post(a,'/api/ask',{question:'Who is the admin?',save:true})).json()
  assert.equal(result.answer,'Arm.AI Hub administrator: aar****ev@gmail.com')
  assert.ok(result.chatId && !result.trace)
  assert.equal((await b.request.get(guest+'/api/chats/'+result.chatId)).status(),404)
  assert.deepEqual(await (await b.request.get(guest+'/api/chats')).json(),[])
  const bank = await post(b,'/api/ask',{question:'What projects are active at ArMoney Bank?'})
  assert.equal((await bank.json()).topic,'bank-zpb')
  console.log('Guest isolation, bank routing, administrator contact and theme checks passed.')
  const accounts = fs.readFileSync(process.env.LOCALAPPDATA+'/AgenticRAG-hub/accounts.txt','utf8')
  for(const username of ['ivan','anna']){
    const p = await browser.newPage()
    await p.goto(local)
    await p.getByText('Sign in with Keycloak').click()
    await p.locator('#username').fill(username)
    await p.locator('#password').fill(accounts.split(/\r?\n/).find(x=>x.startsWith(username+' = ')).split(' = ')[1])
    await p.locator('#kc-login').click()
    await p.getByLabel('Question').waitFor()
    const debug = p.getByRole('button',{name:'Debug Mode'})
    const r = await p.request.post(local+'/api/ask',{data:{question:'Who is Vasya Pupkin?',debug:true}})
    if(username==='ivan'){
      assert.equal(await debug.count(),0)
      assert.equal(r.status(),403)
      continue
    }
    const answer = await r.json()
    assert.ok(answer.trace.some(h=>h.to==='People' && h.reason.includes('Retrieved')))
    await debug.click()
    await p.getByLabel('Question').fill('Who is the admin?')
    const response = p.waitForResponse(local+'/api/ask')
    await p.getByRole('button',{name:'Send',exact:true}).click()
    const lines = (await (await response).text()).trim().split('\n').map(JSON.parse)
    const id = lines.at(-1).reply.chatId
    try {
      await p.locator('.trace').getByText(/Administrator contact matched/).waitFor()
      assert.ok(!(await (await p.request.get(local+'/api/chats/'+id)).text()).includes('Administrator contact matched'))
    } finally { await p.request.delete(local+'/api/chats/'+id) }
  }
  console.log('Admin debug trace, history redaction and reader denial passed.')
} finally { await browser.close() }
