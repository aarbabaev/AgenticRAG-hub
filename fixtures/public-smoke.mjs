import {chromium} from 'playwright-core'
import assert from 'node:assert/strict'

const app='https://arm.ai-hub.aarbabaev.dev'
const auth='https://auth.arm.ai-hub.aarbabaev.dev'
const browser=await chromium.launch({channel:'chrome'})
try {
  const page=await browser.newPage()
  page.setDefaultTimeout(30000)
  page.on('response',r=>{if(r.status()>=400)console.log(new URL(r.url()).pathname,r.status())})
  await page.goto(app)
  const signin=page.getByRole('button',{name:'Enter demo'})
  await signin.waitFor()
  assert.equal(new URL(page.url()).origin,auth)
  await signin.click()
  await page.getByLabel('Question').waitFor()
  assert.equal(page.url(),app+'/')
  const user=await (await page.request.get(app+'/api/me')).json()
  assert.equal(user.admin,false)
  assert.equal((await page.request.get(app+'/api/admin/users')).status(),404)
  await page.getByLabel('Question').fill('Who is Vasya Pupkin?')
  const sent=page.waitForResponse(app+'/api/ask')
  await page.getByRole('button',{name:'Send',exact:true}).click()
  const reply=JSON.parse((await (await sent).text()).trim().split('\n').at(-1)).reply
  assert.equal(reply.topic,'people')
  assert.match(reply.answer,/Project Manager/i)
  assert.equal((await page.request.delete(app+'/api/chats/'+reply.chatId,{headers:{Origin:app}})).status(),204)
  await page.getByRole('button',{name:'Sign out'}).click()
  await signin.waitFor()
  assert.equal(new URL(page.url()).origin,auth)
  console.log('HTTPS, guest sign-in, redirect, admin isolation, streamed answer, cleanup and sign-out passed.')
} finally {await browser.close()}
