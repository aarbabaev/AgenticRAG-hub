import {spawn} from 'node:child_process'
import {readFileSync} from 'node:fs'
import {setTimeout as sleep} from 'node:timers/promises'
import assert from 'node:assert/strict'

const config = JSON.parse(readFileSync('Hub/appsettings.json', 'utf8'))
const base = config.Urls
const children = []
const testing = process.argv.includes('--test')
function launch(project, ...args) {
  const proc = spawn('dotnet', ['bin/Debug/net10.0/'+project+'.dll', ...args], {
    cwd: project, windowsHide: true, stdio: 'inherit',
    env: {...process.env, DOTNET_ENVIRONMENT:'Development', ASPNETCORE_ENVIRONMENT:'Development'}
  })
  children.push(proc)
  proc.once('exit', code => { if (!proc.killed) process.exit(code || 1) })
}
process.on('exit', () => children.forEach(p => p.kill()))
process.on('SIGINT', () => process.exit(0))
process.on('SIGTERM', () => process.exit(0))
const testDb = 'test-'+process.pid+'.db'
for (const t of config.Topics) {
  const extra = testing && t.Id==='people' ? ['--ConnectionStrings:People','Data Source='+testDb] : []
  launch('Specialist','--Topic',t.Id,'--urls',t.Url,...extra)
}
launch('Hub')
await Promise.all([base,...config.Topics.map(t=>t.Url)].map(async url => {
  for (let i=0;i<100;i++) {
    try { if ((await fetch(url+'/health')).ok) return } catch {}
    await sleep(200)
  }
  throw Error('Startup timeout for '+url)
}))
console.log('AI Hub ready at '+base)
if (testing) {
  let cookie = ''
  async function call(path, status=200, body) {
    const response = await fetch(base+path, {
      method:body?'POST':'GET', headers:{cookie,'Content-Type':'application/json'},
      body:JSON.stringify(body)
    })
    assert.equal(response.status,status,path)
    cookie = response.headers.get('set-cookie')?.split(';')[0] ?? cookie
    return response
  }
  assert.match(await (await call('/')).text(), /id="root"/)
  await call('/api/me',401)
  await call('/demo',200,{})
  const topics = await (await call('/api/topics')).json()
  assert.equal(topics.length,4)
  for (const t of topics) {
    const result = await (await call('/api/ask',200,{question:t.example})).json()
    assert.equal(result.topic,t.id)
    assert.ok(result.sources.length, t.example)
    if(t.id==='people') assert.match(result.answer,/Anna Volkova/)
    else assert.ok((await (await call('/api/documents/'+t.id)).json()).length)
    console.log(t.id,result.sources)
  }
  await call('/api/ask',422,{question:'Weather?'})
  await call('/api/ask',400,{question:'  '})
  assert.equal((await fetch(config.Topics[0].Url+'/documents')).status,401)
  await call('/logout',200,{})
  await call('/api/me',401)
  await call('/demo?profile=ivan',200,{})
  assert.deepEqual((await (await call('/api/topics')).json()).map(t=>t.id),['people','hr'])
  await call('/api/documents/bank-zpb',403)
  await call('/api/ask',403,{topic:'bank-zpb',question:'Projects?'})
  await call('/api/ask',422,{question:'Projects at ZhopPromBank?'})
  const {DatabaseSync} = await import('node:sqlite')
  const db = new DatabaseSync('Specialist/'+testDb)
  db.exec("DELETE FROM TopicGrants WHERE EmployeeId=5 AND TopicId='hr'")
  await call('/api/documents/hr',403)
  db.exec("INSERT INTO TopicGrants VALUES (5,'hr')")
  await call('/api/documents/hr')
  db.close()
  console.log('Smoke tests passed')
  process.exit(0)
}
