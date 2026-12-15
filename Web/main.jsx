import {History, Trash2, Square} from 'lucide-react'
import Admin from './Admin.jsx'
import React, {useEffect, useRef, useState} from 'react'
import {createRoot} from 'react-dom/client'
import {ArrowUp, ArrowUpRight, BookOpen, CalendarDays, ChevronDown, FileText, Landmark, Layers, LoaderCircle, LogOut, Menu, Plus, ShieldCheck, Sparkles, Users, X} from 'lucide-react'
import '@fontsource-variable/manrope'
import './style.css'

const icons = {people: Users, hr: CalendarDays, policy: ShieldCheck}
function Icon({id}) {
  const Symbol = icons[id] || (id?.startsWith('bank') ? Landmark : id ? BookOpen : Sparkles)
  return <span className="icon" data-id={id}><Symbol size={18}/></span>
}

function Mark() {
  return <svg className="mark" viewBox="-52 -52 104 104" aria-hidden="true">
    <defs><linearGradient id="ink" gradientTransform="rotate(35)">
      <stop stopColor="#40bdea"/><stop offset="1" stopColor="#5834ec"/>
    </linearGradient></defs>
    {Array.from({length: 24}, (_,i) =>
      <ellipse key={i} cy="-15" rx="14" ry="31" transform={`rotate(${i*15})`} stroke="url(#ink)" fill="none" strokeWidth="1.75"/>
    )}
  </svg>
}

async function request(url, body) {
  const response = await fetch(url, body === undefined ? {} : body==='DELETE' ? {method:'DELETE'} :
    body instanceof File ? {method:'POST',headers:{'Content-Type':'application/octet-stream'},body} : {
    method: 'POST', headers: {'Content-Type':'application/json'}, body: body && JSON.stringify(body)
  })
  if (response.status === 401 && url === '/api/me') return null
  if (response.status === 401) {
    location.reload()
    throw new Error('Your session has expired.')
  }
  const data = await response.json().catch(() => null)
  if (!response.ok) throw new Error(data?.error || 'Service unavailable. Please try again.')
  return data
}

function App() {
  const [user,setUser] = useState()
  const [topics,setTopics] = useState([])
  const [local,setLocal] = useState(false)
  const [demo,setDemo] = useState(false)
  const [error,setError] = useState('')
  useEffect(() => {
    async function init(){
      const auth = await request('/api/auth')
      setDemo(auth.demo)
      setLocal(auth.local)
      const me = await request('/api/me')
      if (me) setTopics(await request('/api/topics'))
      setUser(me)
    }
    init().catch(e => setError(e.message))
  }, [])
  async function session(path){
    try {
      if(local && path==='/logout'){
        const form = document.createElement('form')
        form.method='post'
        form.action=path
        document.body.appendChild(form)
        form.submit()
        return
      }
      await request(path,null)
      location.replace('/')
    } catch(e) { setError(e.message) }
  }
  if (error) return <main><p role="alert">{error}</p><button onClick={() => location.reload()}>Reload page</button></main>
  if (user === undefined) return <main><LoaderCircle className="spin"/></main>
  if (!user) return <main><section className="login">
    <Mark/><h1>AI Hub</h1><p>Find people, projects and company policies in one place.</p>
    {demo ? <><button className="primary" onClick={() => session('/demo')}>Anna Volkova · All topics <ArrowUpRight/></button>
      <button onClick={() => session('/demo?profile=ivan')}>Ivan Petrov · Limited access <ArrowUpRight/></button></>
      : <a className="primary" href="/login">{local ? "Sign in with Keycloak" : "Sign in with Microsoft"} <ArrowUpRight/></a>}
    <small>{demo ? 'Demo data · Fictional employees' : 'For company employees only'}</small>
  </section></main>
  return <Workspace {...{user,topics,demo}} logout={() => session('/logout')}/>
}

function Workspace({user,topics,demo,logout}) {
  const [topic,choose] = useState('')
  const [open,toggle] = useState(false)
  const [admin,manage] = useState(false)
  const [library,show] = useState(false)
  const [question,edit] = useState('')
  const [messages,update] = useState([])
  const [pending,wait] = useState(false)
  const [chats,setChats]=useState([])
  const [chat,setChat]=useState(null)
  const abort=useRef()
  async function refresh(){
    const list=await request('/api/chats')
    setChats(list)
  }
  useEffect(()=>{refresh().catch(()=>setChats([]))},[])
  async function reopen(id){
    wait(true)
    try {
      const turns=await request('/api/chats/'+id)
      update(turns.flatMap(t=>[{question:t.question},t.result]))
      setChat(id)
      choose('')
      edit('')
      toggle(false)
    } catch {start('');update([{error:'Conversation unavailable.'}]);setChats([])}
    finally {wait(false)}
  }
  async function remove(id){
    if(!confirm('Permanently delete this conversation?'))return
    await request('/api/chats/'+id,'DELETE')
    if(chat===id)start('')
    await refresh()
  }
  const end = useRef()
  const field = useRef()
  const selected = topics.find(t=>t.id===topic)
  useEffect(() => {end.current?.scrollIntoView({block:'end'})}, [messages])
  function start(id) {
    setChat(null)
    choose(id)
    update([])
    edit('')
    toggle(false)
    field.current?.focus()
  }
  async function ask(value, id) {
    const q = value.trim()
    if (!q || pending) return
    edit('')
    wait(true)
    const history = [...messages,{question:q}]
    const controller=new AbortController()
    abort.current=controller
    update([...history,{status:'Planning…'}])
    try {
      const response=await fetch('/api/ask',{method:'POST',signal:controller.signal,headers:{'Content-Type':'application/json'},
        body:JSON.stringify({question:q,topic:id||null,save:true,stream:true,chatId:chat})})
      if(response.status===401){location.reload();return}
      if(!response.ok)throw Error((await response.json()).error||'Request failed.')
      const reader=response.body.pipeThrough(new TextDecoderStream()).getReader()
      let buffer='',answer='',plan={},complete=false
      for(;;){
        const {done,value}=await reader.read()
        if(done)break
        const lines=(buffer+value).split('\n')
        buffer=lines.pop()
        for(const line of lines){
          if(!line)continue
          const event=JSON.parse(line)
          if(event.type==='error')throw Error(event.error)
          if(event.type==='plan'){plan=event;update([...history,{...plan,status:'Checking sources…'}])}
          if(event.type==='token'){answer+=event.delta;update([...history,{...plan,answer}])}
          if(event.type==='done'){
            complete=true
            update([...history,event.reply])
            setChat(event.reply.chatId)
            refresh().catch(()=>setChats([]))
          }
        }
      }
      if(!complete)throw Error('The connection was interrupted.')
    } catch(e) {
      const stopped=controller.signal.aborted
      update([...history,{error:stopped?'Stopped.':e.message}])
      edit(q)
    } finally {abort.current=null;wait(false)}
  }
  return <div className="workspace">
    {open && <button className="veil" aria-label="Close menu" onClick={()=>toggle(false)}/>}
    <aside className={open?'open':''}>
      <div className="brand"><span><Layers size={22}/></span> AI Hub</div>
      <button className="primary" disabled={pending} onClick={()=>start('')}><Plus/>New chat</button>
      <button className="nav" onClick={()=>{toggle(false);show(true)}}><BookOpen size={19}/>Documents</button>
      {user.admin && <button className="nav" disabled={pending} onClick={()=>{toggle(false);manage(true)}}><ShieldCheck size={19}/>Admin panel</button>}
      <small>Topics</small>
      <nav>
        {[{id:'',title:'All topics'},...topics].map(t=>
          <button key={t.id} disabled={pending} aria-pressed={t.id===topic} onClick={()=>start(t.id)}>
            <Icon id={t.id}/>{t.title}
          </button>)}
      </nav>
      {chats.length>0 && <><small className="recents"><History size={14}/>Recent chats</small>
      <div className="history">{chats.map(c=><div key={c.id} data-current={chat===c.id}>
        <button title={c.title} disabled={pending} onClick={()=>reopen(c.id)}>{c.title}</button>
        <button aria-label="Delete chat" disabled={pending} onClick={()=>remove(c.id)}><Trash2 size={14}/></button>
      </div>)}</div></>}
      <footer><b>{user.name.split(' ').map(s=>s[0]).join('').slice(0,2)}</b>
        <div>{user.name}<small title={user.email}>{user.email}</small></div>
        <button title="Sign out" aria-label="Sign out" onClick={logout}><LogOut size={18}/></button>
      </footer>
    </aside>
    <article>
      <header><button className="mobile" aria-label="Menu" onClick={()=>toggle(true)}><Menu/></button>
        {selected?.title || 'All topics'}{demo && <small>Demo mode</small>}
      </header>
      <main className={messages.length?'chat':''}>
        {!messages.length ? <><Mark/><h1>What would you like to know?</h1>
          <p>{selected ? 'Searching within the selected topic' : 'Ask a question and I’ll find the right source.'}</p></> :
          <section className="thread" aria-live="polite">
            {messages.map((m,i)=>m.question ? <div className="bubble" key={i}>{m.question}</div> :
              <div className="answer" key={i}>
                <strong><Icon id={m.topic}/>{m.topics?.map(id=>topics.find(t=>t.id===id)?.title||id).join(' + ') || 'AI Hub'}</strong>
                {m.error || m.status || m.answer}
                <div>{m.sources?.map((s,j)=><small key={j}><FileText size={14}/>{m.links?.[j] ? <a target="_blank" rel="noreferrer" href={'/api/files/'+(m.sourceTopics?.[j]||m.topic)+'/'+m.links[j]}>{s}</a> : s}</small>)}</div>
              </div>)}
            {pending && <LoaderCircle className="spin"/>}<div ref={end}/>
          </section>}
        <form onSubmit={e=>{e.preventDefault();ask(question,topic)}}>
          <textarea ref={field} aria-label="Question" placeholder="Type your question…" rows={2} maxLength={1500}
            value={question} disabled={pending} onChange={e=>edit(e.target.value)}
            onKeyDown={e=>{if(e.key==='Enter' && !e.shiftKey && !e.nativeEvent.isComposing){e.preventDefault();ask(question,topic)}}}/>
          <div className="tools">
            <label><Icon id={topic}/>{selected?.title || 'Auto-select topic'}<ChevronDown size={15}/>
              <select aria-label="Topic" value={topic} disabled={pending} onChange={e=>choose(e.target.value)}>
                <option value="">Auto-select topic</option>
                {topics.map(t=><option key={t.id} value={t.id}>{t.title}</option>)}
              </select>
            </label>
            {pending?<button type="button" className="primary" aria-label="Stop generation" onClick={()=>abort.current?.abort()}><Square size={16}/></button>:
            <button className="primary" disabled={!question.trim()} aria-label="Send"><ArrowUp/></button>}
          </div>
        </form>
        {!messages.length && <section className="examples">
          {(selected ? [selected] : topics).filter(t=>t.example).map(t=>
            <button key={t.id} disabled={pending} onClick={()=>ask(t.example,topic)}>
              <strong><Icon id={t.id}/>{t.title}<ArrowUpRight size={16}/></strong>{t.example}
            </button>)}
        </section>}
        <small>Check important details against the original sources.</small>
      </main>
    </article>
    {admin && <Admin request={request} close={changed=>changed ? location.reload() : manage(false)}/>}
    {library && <Library topics={topics} initial={topic} close={()=>show(false)}/>}
  </div>
}

function Library({topics,initial,close}) {
  const dialog = useRef()
  const [id,setId] = useState(initial || topics.find(t=>t.id!=='people')?.id || topics[0]?.id)
  const [docs,setDocs] = useState()
  const [error,setError] = useState('')
  useEffect(()=>{ dialog.current.showModal() },[])
  useEffect(()=>{
    let live = true
    setDocs(null)
    setError('')
    if (id) Promise.all([request('/api/documents/'+encodeURIComponent(id)),id==='people'?[]:request('/api/files/'+encodeURIComponent(id))])
      .then(([data,files])=>live && setDocs([...files,...data])).catch(e=>live && setError(e.message))
    return ()=>{live=false}
  },[id])
  return <dialog ref={dialog} onClose={close} aria-label="Documents">
    <header>Documents<button aria-label="Close" onClick={close}><X/></button></header>
    <select aria-label="Section" value={id} onChange={e=>setId(e.target.value)}>
      {topics.map(t=><option key={t.id} value={t.id}>{t.title}</option>)}
    </select>
    {error || (!id || docs?.length===0 ? <p>No documents in this section.</p> : !docs ? <LoaderCircle className="spin"/> :
      docs.map((d,i)=>d.id ? <a key={d.id} className="sourceLink" target="_blank" rel="noreferrer" href={'/api/files/'+id+'/'+d.id}><FileText size={17}/>{d.name} · v{d.version}</a> : <details key={id+i}><summary>{d.title}</summary>{d.text}</details>))}
  </dialog>
}
createRoot(document.getElementById('root')).render(<App/>)
