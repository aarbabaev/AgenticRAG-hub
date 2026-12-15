import Monitor from './Monitor.jsx'
import React, {useEffect, useRef, useState} from 'react'
import {X, ShieldCheck, Plus} from 'lucide-react'
import './admin.css'

export default function Admin({request, close}) {
  const ref = useRef()
  const [tab, select] = useState('Access')
  const [users, setUsers] = useState([])
  const [catalog, setCatalog] = useState({topics:[],slots:[]})
  const [visible, setVisible] = useState([])
  const [id, choose] = useState(2)
  const [busy, wait] = useState(false)
  const [message, notify] = useState('')
  const [error, warn] = useState('')
  const changed = useRef(false)
  const user = users.find(u=>u.id===id) || users[0]
  async function refresh() {
    const [a,b,c] = await Promise.all(['/admin/users','/admin/catalog','/topics'].map(p=>request('/api'+p)))
    setUsers(a)
    setCatalog(b)
    setVisible(c.filter(t=>t.id!=='people'))
  }
  useEffect(()=>{
    ref.current.showModal()
    refresh().catch(e=>warn(e.message))
  },[])
  async function save(body, message, path='/users', after) {
    notify('')
    warn('')
    wait(true)
    try {
      await request('/api/admin'+path,body)
      changed.current = true
      await refresh()
      if (after) await after()
      notify(message)
    } catch(e) { warn(e.message) }
    finally { wait(false) }
  }
  function submit(e) {
    e.preventDefault()
    const form = e.currentTarget
    const data = Object.fromEntries(new FormData(form))
    if(tab==='Employees') {
      save({...data,action:'create',managerId:Number(data.managerId)||null},'Employee created. Assign permissions under Access.','/users',()=>form.reset())
    } else if(tab==='Banks') {
      save({...data,action:'bank'},'Bank connected. Grant access before adding sources.','/users',()=>form.reset())
    } else {
      save({...data,action:'link',id:user.id},'Identity linked.')
    }
  }
  return <dialog ref={ref} className="admin" onCancel={e=>{if(busy)e.preventDefault()}} onClose={()=>close(changed.current)}>
    <header><strong><ShieldCheck/>Admin panel</strong><button aria-label="Close" disabled={busy} onClick={()=>ref.current.close()}><X/></button></header>
    <div className="tabs">{['Access','Employees','Banks','Documents','Monitoring'].map(t=>
      <button key={t} aria-pressed={t===tab} disabled={busy} onClick={()=>{select(t);warn('');notify('')}}>{t}</button>)}</div>
    {error && <p role="alert">{error}</p>}
    {busy && <p role="status">Processing…</p>}
    {message && <p role="status">{message}</p>}
    <fieldset disabled={busy} key={tab}>
    {tab==='Monitoring' && <Monitor request={request}/>}
    {tab==='Access' && user && <>
      <label>Employee<select value={user.id} onChange={e=>{choose(Number(e.target.value));notify('');warn('')}}>
        {users.map(u=><option key={u.id} value={u.id}>{u.name} · {u.email}</option>)}</select></label>
      <small>{user.jobTitle} · {user.linked?'Identity linked':'Directory only'}</small>
      <h3>Topic permissions</h3>
      {catalog.topics.map(t=><label key={t.id} className="permission">{t.title}
        <input type="checkbox" checked={user.grants.includes(t.id)}
          onChange={e=>save({action:'grant',id:user.id,topic:t.id,allow:e.target.checked},'Permissions updated.')}/></label>)}
      {!user.linked && <form key={user.id} onSubmit={submit}>
        <label>SSO user ID (UUID)<input name="subject" placeholder="00000000-0000-0000-0000-000000000000" required/></label>
        <button className="primary">Link identity</button>
      </form>}
    </>}
    {tab==='Employees' && <form onSubmit={submit}>
      <h3>Create employee</h3>
      {Object.entries({firstName:'First name',lastName:'Last name',email:'Work email',jobTitle:'Job title'}).map(([key,label])=>
        <label key={key}>{label}<input type={key==='email'?'email':'text'} name={key} maxLength={120} required/></label>)}
      <label>Manager<select name="managerId"><option value="">No manager</option>
        {users.map(u=><option key={u.id} value={u.id}>{u.name}</option>)}</select></label>
      <button className="primary"><Plus size={17}/>Create employee</button>
      <small>New employees have no access until an identity and topics are assigned.</small>
    </form>}
    {tab==='Banks' && <>
      <h3>Connected banks</h3>
      {catalog.topics.filter(t=>t.id.startsWith('bank-')).map(t=><div key={t.id} className="permission">{t.title}<small>{t.id}</small></div>)}
      {catalog.slots.length ? <form onSubmit={submit}>
        <label>Bank name<input name="title" maxLength={120} required/></label>
        <label>Available service<select name="topic">{catalog.slots.map(s=><option key={s}>{s}</option>)}</select></label>
        <button className="primary">Connect bank</button>
        <small>This assigns a dedicated service permanently. No employee receives automatic access.</small>
      </form> : <p>No spare services. Provision another bank instance to connect a new bank.</p>}
    </>}
    {tab==='Documents' && <Sources topics={visible} {...{save,request,warn,notify}}/>}
    </fieldset>
    {changed.current && <small>Closing the panel refreshes the workspace. Saved chats remain in your history.</small>}
  </dialog>
}

function Sources({topics,save,request,warn,notify}) {
  const [id,select] = useState('')
  const [docs,setDocs] = useState([])
  const [index,edit] = useState(-1)
  const topic = id || topics[0]?.id
  const path = '/documents/'+topic
  const doc = docs[index]
  useEffect(()=>{
    let active = true
    setDocs([])
    edit(-1)
    if(topic) request('/api/admin'+path).then(d=>{if(active)setDocs(d)}).catch(e=>warn(e.message))
    return ()=>{active=false}
  },[topic])
  if(!topic) return <p>Grant yourself a document topic under Access first.</p>
  async function reload() {
    setDocs(await request('/api/admin'+path))
    edit(-1)
  }
  function submit(e) {
    e.preventDefault()
    const form = e.currentTarget
    const data = Object.fromEntries(new FormData(form))
    data.keywords = data.keywords.split(',').map(s=>s.trim()).filter(Boolean)
    save({action:doc?'update':'add',document:data},'Source published.',path,async()=>{form.reset();await reload()})
  }
  return <>
    <label>Topic<select value={topic} onChange={e=>{notify('');warn('');select(e.target.value)}}>
      {topics.map(t=><option key={t.id} value={t.id}>{t.title}</option>)}</select></label>
    <Uploads key={topic} {...{topic,request,save,warn}}/>
    <h3>Manual entries</h3>
    <label>Source<select value={index} onChange={e=>edit(Number(e.target.value))}><option value={-1}>+ New document</option>
      {docs.map((d,i)=><option value={i} key={d.title}>{d.title}</option>)}</select></label>
    <form key={topic+':'+index} onSubmit={submit}>
      <label>Title<input name="title" readOnly={!!doc} defaultValue={doc?.title} maxLength={120} required/></label>
      <label>Content<textarea name="text" defaultValue={doc?.text} rows={6} maxLength={12000} required/></label>
      <label>Search keywords, separated by commas<input name="keywords" defaultValue={doc?.keywords.join(', ')} required/></label>
      <button className="primary">Publish document</button>
      {doc && <button type="button" className="danger" onClick={()=>{
        if(confirm('Remove this document from the topic?'))save({action:'remove',document:doc},'Document removed.',path,reload)
      }}>Remove document</button>}
    </form>
  </>
}

function Uploads({topic, request, save, warn}) {
  const [files,setFiles] = useState([])
  const path='/files/'+encodeURIComponent(topic)
  const reload=async()=>setFiles(await request('/api'+path))
  useEffect(()=>{reload().catch(e=>warn(e.message))},[topic])
  function submit(e){
    e.preventDefault()
    const form=e.currentTarget
    const file=form.upload.files[0]
    if(!file || !file.size || file.size>10485760) return warn('Choose a file up to 10 MiB.')
    if(files.some(f=>f.name.toLowerCase()===file.name.toLowerCase()) && !confirm('Replace the current version? Old links will expire.'))return
    save(file,'Indexed and ready for search.',path+'?name='+encodeURIComponent(file.name),async()=>{form.reset();await reload()})
  }
  return <section className="uploads">
    <h3>Indexed files</h3>
    {files.map(f=><div key={f.id} className="permission"><div>
      <a href={'/api'+path+'/'+f.id} target="_blank" rel="noreferrer">{f.name}</a>
      <small>Version {f.version} · {f.chunks} passages</small></div>
      <button type="button" className="danger" onClick={()=>{
        if(confirm('Delete '+f.name+' and its search index?'))save('DELETE','File removed.',path+'/'+f.id,reload)
      }}>Delete</button></div>)}
    <form onSubmit={submit}>
      <label>PDF, Word or Excel · 10 MiB max<input type="file" name="upload" accept=".pdf,.docx,.xlsx" required/></label>
      <button className="primary">Upload and index</button>
    </form>
  </section>
}
