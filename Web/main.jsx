import logo from './arm.svg'
import {Sun, Moon, Monitor, History, Trash2, Square, Copy, Check, ThumbsUp, ThumbsDown, Search} from 'lucide-react'
import Admin from './Admin.jsx'
import React, {useEffect, useRef, useState} from 'react'
import {createRoot} from 'react-dom/client'
import {ArrowUp, ArrowUpRight, BookOpen, CalendarDays, ChevronDown, FileText, Landmark, LoaderCircle, LogOut, Menu, Plus, ShieldCheck, Sparkles, Users, X} from 'lucide-react'
import '@fontsource-variable/manrope'
import './style.css'

const product = 'Arm.AI Hub'
function Brand(){
  return <span className="wordmark" aria-label={product}>Arm<b>.AI</b> Hub</span>
}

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
  const [guest,setGuest] = useState(false)
  const [preview,setPreview] = useState()
  const [local,setLocal] = useState(false)
  const [demo,setDemo] = useState(false)
  const [error,setError] = useState('')
  useEffect(() => {
    async function init(){
      const auth = await request('/api/auth')
      setDemo(auth.demo)
      setLocal(auth.local)
      setGuest(auth.guest)
      setPreview(auth.preview)
      if (auth.guest && auth.authOrigin) {
        if (location.origin === auth.authOrigin) { setUser(null); return }
        const code = new URLSearchParams(location.hash.slice(1)).get('ticket')
        if (code) {
          history.replaceState(null,'','/')
          await request('/exchange',{code})
        }
      }
      const me = await request('/api/me')
      if (!me && auth.authOrigin) { location.replace(auth.authOrigin); return }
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
    <img width="68" height="68" src={logo} alt=""/><h1><Brand/></h1><p>Find people, projects and company policies in one place.</p>
    {guest ? <GuestLogin/> : demo ? <><button className="primary" onClick={() => session('/demo')}>Anna Volkova · All topics <ArrowUpRight/></button>
      <button onClick={() => session('/demo?profile=ivan')}>Ivan Petrov · Limited access <ArrowUpRight/></button></>
      : <a className="primary" href="/login">{local ? "Sign in with Keycloak" : "Sign in with Microsoft"} <ArrowUpRight/></a>}
    {preview && <a className="guestLink" href={preview}>Try the guest demo <ArrowUpRight size={16}/></a>}
    {preview && <div className="hint">Demo login <b>guest</b> · Password <b>TryArmAI</b></div>}
    {!preview && <small>{demo || guest ? 'Demo data · Fictional employees' : 'For company employees only'}</small>}
    <a className="founder" href="https://github.com/aarbabaev" target="_blank" rel="noreferrer">Founded by Arman</a>
    <ThemePicker/>
  </section></main>
  return <Workspace {...{user,topics,demo:demo || guest}} logout={() => session('/logout')}/>
}

function GuestLogin(){
  const [busy,setBusy]=useState(false)
  const [error,setError]=useState('')
  async function submit(e){
    e.preventDefault()
    setBusy(true)
    try {
      const result = await request('/guest',Object.fromEntries(new FormData(e.currentTarget)))
      location.replace(result?.redirect || '/')
    } catch(e) {
      setError('Check the demo credentials or try again in a minute.')
      setBusy(false)
    }
  }
  return <form className="guestForm" onSubmit={submit}>
    <div className="hint">Demo login <b>guest</b> · Password <b>TryArmAI</b></div>
    <label>Username<input name="username" autoComplete="off" defaultValue="guest" required/></label>
    <label>Password<input name="password" autoComplete="off" type="password" defaultValue="TryArmAI" required/></label>
    <button className="primary" disabled={busy}>Enter demo <ArrowUpRight size={18}/></button>
    {error && <div role="alert">{error}</div>}
    <small>Use fictional data only. The owner may receive your IP, approximate location, network provider, browser, OS and sign-in time via Telegram. Chats expire after one day.</small>
  </form>
}

const themes = {system: Monitor, light: Sun, dark: Moon}
const themeKey = 'arm.theme'
function readTheme() {
  try {
    const value = localStorage.getItem(themeKey)
    if (Object.hasOwn(themes, value)) return value
  } catch { /* Storage may be disabled. */ }
  return 'system'
}
function applyTheme(value) {
  document.documentElement.dataset.theme = value
}
applyTheme(readTheme())

function ThemePicker() {
  const [value, setValue] = useState(() => document.documentElement.dataset.theme)
  const Symbol = themes[value]
  function change(next) {
    setValue(next)
    applyTheme(next)
    try { localStorage.setItem(themeKey, next) } catch { /* Keep the session preference. */ }
  }
  return <label className="themePicker">
    <Symbol size={17}/>Theme<span>{value}</span><ChevronDown size={15}/>
    <select aria-label="Theme" value={value} onChange={e => change(e.target.value)}>
      <option value="system">System</option>
      <option value="light">Light</option>
      <option value="dark">Dark</option>
    </select>
  </label>
}

function Workspace({user,topics,demo,logout}) {
  const [debug,setDebug]=useState(false)
  const [topic,choose] = useState('')
  const [open,toggle] = useState(false)
  const [admin,manage] = useState(false)
  const [library,show] = useState(false)
  const [question,edit] = useState('')
  const [messages,update] = useState([])
  const [pending,wait] = useState(false)
  const [chats,setChats]=useState([])
  const [chat,setChat]=useState(null)
  const [filter,setFilter]=useState('')
  const [matches,setMatches]=useState(null)
  useEffect(()=>{
    let live=true
    setMatches(null)
    if(!filter.trim())return
    const timer=setTimeout(()=>request('/api/chats/search',{query:filter}).then(rows=>{
      if(live)setMatches(rows)
    }).catch(()=>{if(live)setMatches([])}),220)
    return ()=>{live=false;clearTimeout(timer)}
  },[filter,chats])
  const visibleChats=filter.trim() ? matches||[] : chats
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
      update(turns.flatMap((t,turn)=>[{question:t.question},{...t.result,turn,rating:t.rating}]))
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
    setFilter('')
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
        body:JSON.stringify({question:q,topic:id||null,save:true,stream:true,debug,chatId:chat})})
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
          if(event.type==='error')throw Object.assign(Error(event.error),{trace:event.trace})
          if(event.type==='plan'){plan=event;update([...history,{...plan,status:'Checking sources…'}])}
          if(event.type==='token'){answer+=event.delta;update([...history,{...plan,answer}])}
          if(event.type==='done'){
            complete=true
            update([...history,{...event.reply,turn:history.filter(m=>m.chatId).length}])
            setChat(event.reply.chatId)
            refresh().catch(()=>setChats([]))
          }
        }
      }
      if(!complete)throw Error('The connection was interrupted.')
    } catch(e) {
      const stopped=controller.signal.aborted
      update([...history,{trace:e.trace,error:stopped?'Stopped.':e.message}])
      edit(q)
    } finally {abort.current=null;wait(false)}
  }
  return <div className="workspace">
    {open && <button className="veil" aria-label="Close menu" onClick={()=>toggle(false)}/>}
    <aside className={open?'open':''}>
      <div className="brand"><img src={logo} width="36" height="36" alt=""/><Brand/></div>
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
      <div className="chatSearch"><Search size={15}/><input type="search" placeholder="Search chats" aria-label="Search chats" value={filter} onChange={e=>setFilter(e.target.value)}/></div>
      <div className="history">
        {filter.trim()&&!visibleChats.length&&<small>{matches?'No matching chats':'Searching…'}</small>}
        {visibleChats.map(c=><div key={c.id} data-current={chat===c.id}>
        <button title={c.title} disabled={pending} onClick={()=>reopen(c.id)}>{c.title}</button>
        <button aria-label="Delete chat" disabled={pending} onClick={()=>remove(c.id)}><Trash2 size={14}/></button>
      </div>)}</div></>}
      <ThemePicker/>
      <footer><b>{user.name.split(' ').map(s=>s[0]).join('').slice(0,2)}</b>
        <div>{user.name}<small title={user.email}>{user.email}</small></div>
        <button title="Sign out" aria-label="Sign out" onClick={logout}><LogOut size={18}/></button>
      </footer>
    </aside>
    <article>
      <header><button className="mobile" aria-label="Menu" onClick={()=>toggle(true)}><Menu/></button>
        {selected?.title || 'All topics'}
        {user.admin && <button className="debug" aria-pressed={debug} onClick={()=>setDebug(!debug)}>Debug Mode</button>}
        {demo && <small>Demo mode</small>}
      </header>
      <main className={messages.length?'chat':''}>
        {!messages.length ? <><Mark/><h1>What would you like to know?</h1>
          <p>{selected ? 'Searching within the selected topic' : 'Ask a question and I’ll find the right source.'}</p></> :
          <section className="thread" aria-live="polite">
            {messages.map((m,i)=>m.question ? <div className="bubble" key={i}>{m.question}</div> :
              <div className="answer" key={i}>
                <strong><Icon id={m.topic}/>{m.topics?.map(id=>topics.find(t=>t.id===id)?.title||id).join(' + ') || product}</strong>
                {m.error || m.status || m.answer}
                <div>{m.sources?.map((s,j)=><small key={j}><FileText size={14}/>{m.links?.[j] ? <a target="_blank" rel="noreferrer" href={'/api/files/'+(m.sourceTopics?.[j]||m.topic)+'/'+m.links[j]}>{s}</a> : s}</small>)}</div>
                {user.admin && debug && m.trace && <details className="trace" open>
                  <summary>Request trace · {m.trace.length} steps</summary>
                  {m.trace.map((s,n)=><div key={n}>
                    <b>{s.from} → {s.to}</b> · +{s.start} ms · {s.ms} ms<br/>{s.reason}
                  </div>)}
                </details>}
                {m.chatId && <AnswerTools key={m.chatId+':'+m.turn} message={m}/>}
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

function AnswerTools({message}){
  const [vote,setVote]=useState(message.rating||0)
  const [copied,setCopied]=useState(false)
  const [busy,setBusy]=useState(false)
  const [error,warn]=useState('')
  async function rate(value){
    setBusy(true)
    warn('')
    try{
      const result=await request('/api/chats/'+message.chatId+'/ratings/'+message.turn,{vote:value===vote?0:value})
      setVote(result.vote)
    }catch{warn('Could not save rating.')}
    finally{setBusy(false)}
  }
  async function copy(){
    try{
      await navigator.clipboard.writeText(message.answer)
      warn('')
      setCopied(true)
      setTimeout(()=>setCopied(false),1800)
    }catch{warn('Clipboard unavailable.')}
  }
  return <div className="answerTools">
    <button aria-label="Copy answer" title="Copy answer" onClick={copy}>{copied?<Check size={16}/>:<Copy size={16}/>}</button>
    {[[1,ThumbsUp,'Helpful'],[-1,ThumbsDown,'Not helpful']].map(([value,Icon,label])=>
      <button key={value} title={label} aria-label={label} disabled={busy} aria-pressed={vote===value} onClick={()=>rate(value)}><Icon size={16}/></button>)}
    <span role="status">{error||(copied?'Copied':vote?'Rating saved':'')}</span>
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
