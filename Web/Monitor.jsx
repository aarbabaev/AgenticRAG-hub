import React,{useEffect,useState} from 'react'
import {Activity, Clock3, Shield, TriangleAlert} from 'lucide-react'

export default function Monitor({request}){
  const [data,set]=useState()
  const [error,warn]=useState('')
  useEffect(()=>{
    let live=true, timer
    async function poll(){
      try{
        const result=await request('/api/admin/monitor')
        if(live){set(result);warn('')}
      }catch(e){if(live){set(null);warn(e.message)}}
      finally{if(live)timer=setTimeout(poll,5000)}
    }
    poll()
    return ()=>{live=false;clearTimeout(timer)}
  },[])
  if(!data)return <p>{error||'Loading activity…'}</p>
  const {gpu,topics}=data
  return <section className="monitor">
    <small>Last 24 hours · Latest 10,000 events · Updates every 5s</small>
    <div className="stats">
      {[[Activity,'Questions',data.count],[Clock3,'P95 latency',(data.p95/1000).toFixed(2)+'s'],[TriangleAlert,'Failed or stopped',data.errors],[Shield,'Access denials',data.denied]].map(([Symbol,label,value])=>
        <div key={label}><Symbol size={16}/><b>{value}</b><small>{label}</small></div>)}
    </div>
    <h3>GPU now</h3>
    {gpu?<><progress max="100" value={gpu[0]}/><small>{gpu[0]}% utilization · {(gpu[1]/1024).toFixed(1)} / {(gpu[2]/1024).toFixed(1)} GiB memory</small></>:<small>GPU telemetry unavailable</small>}
    <h3>Topic requests</h3>
    {topics.map(t=><div key={t.id} className="bar"><span>{t.id}</span><progress max={topics[0].count} value={t.count}/><b>{t.count}</b></div>)}
    {!topics.length&&<small>No requests yet.</small>}
    <h3>Answer feedback</h3>
    {!data.feedback?.length?<small>No ratings in the last 24 hours.</small>:<>
      <small>Each answer counts once per topic involved.</small>
      {data.feedback.map(f=><div className="ratingRow" key={f.id}>
        <b>{f.id}</b><span>{f.helpful} helpful</span><span>{f.unhelpful} not helpful</span>
      </div>)}
    </>}
    <h3>Recent activity</h3>
    <div className="audit"><table><thead><tr>{['Time','SSO ID','Action','Topic','Status','ms'].map(h=><th key={h}>{h}</th>)}</tr></thead>
    <tbody>{data.recent.map((r,i)=><tr key={i}><td>{new Date(r.time).toLocaleTimeString()}</td>
      <td title={r.actor}>{r.actor.slice(0,8)}</td><td>{r.action}</td><td>{r.scope||'—'}</td>
      <td style={{color:r.status>=400?'#af3544':'#16725e'}}>{r.status}</td><td>{r.ms}</td></tr>)}</tbody></table></div>
  </section>
}
