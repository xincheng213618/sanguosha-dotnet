import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, ArrowRight, Check, ChevronLeft, ChevronRight, Heart, LoaderCircle, Pause, Search, Volume2 } from 'lucide-react'
import { Modal } from './Controls'
import { artKey, portrait, skins, factions } from './art'
import type { GeneralChoice } from './game/protocol'
import type { Profile } from './preferences'
import { api, request } from './transport'
import { allVoices, voiceUrl, type Voice } from './voices'
import './library.css'
export { Rules } from './Rules'

type Entry = GeneralChoice & { seriesId?:string; groupId?:string; initialHp?:number;
  playable?:boolean; difference?:string }
type Group = {id:string; name:string; title:string; seriesId:string}
type Gallery = {entries:Entry[]; series:{id:string;name:string;description:string}[]; groups:Group[]}
type Props = { profile:Profile; close:()=>void }

let catalog: Promise<Gallery> | undefined
function useGallery() {
  const [gallery,setGallery]=useState<Gallery>({entries:[],series:[],groups:[]})
  const [message,setMessage]=useState('正在载入完整图鉴')
  useEffect(() => {
    let active=true
    const source = catalog ??= request<Gallery>('gallery').catch(e=>{catalog=undefined;throw e})
    void Promise.all([source,request<Entry[]>('custom/gallery').catch(()=>null)]).then(([data,custom]) => {
      if(!active) return
      setGallery({...data,entries:[...data.entries,...(custom ?? [])]})
      setMessage(custom ? '' : '暂时无法读取自定义武将')
    }).catch(async ()=>{
      if(!active) return
      const entries=await api.generals().catch(()=>[])
      if(!active) return
      setGallery({entries,series:[],groups:[]})
      setMessage(entries.length ? '完整图鉴加载失败，目前仅显示经典将池' : '武将加载失败，请检查连接后重试')
    })
    return ()=>{active=false}
  },[])
  return { gallery,message }
}

function artwork(g:Entry) { return g.id.startsWith('custom:') && g.portraitKey ? g.portraitKey : g.id }
function label(g:Entry) { return factions[g.factionId ?? ''] || '群' }

export function ProfilePanel({ profile, close }:Props) {
  const [name, setName] = useState(profile.prefs.name)
  const [avatar, setAvatar] = useState(profile.prefs.avatar)
  const {gallery,message}=useGallery()
  const [q,search]=useState('')
  const [limit,more]=useState(42)
  const options=gallery.entries.filter(g=>(g.name+' '+g.id).toLowerCase().includes(q.trim().toLowerCase()))
  return <Modal title="玩家资料" close={close}>
    <form onSubmit={event => { event.preventDefault(); if (name.trim()) { profile.update({name: name.trim(), avatar}); close() } }}>
      <div className="profile-summary row"><img alt="" src={portrait(avatar,profile.prefs.skins)}/>
        <label className="field grow">对局昵称<input value={name} autoComplete="off" required maxLength={16} onChange={e => setName(e.target.value)} /></label>
      </div>
      <h3>本机头像</h3>
      {message && <small role="status">{message}</small>}
      <input aria-label="搜索头像" placeholder="输入武将名" value={q} onChange={e=>{search(e.target.value);more(42)}}/>
      <div className="avatar-scroll"><div className="avatars">{options.slice(0,limit).map(g =>
        <button className="portrait" aria-pressed={avatar === artwork(g)} key={g.id} aria-label={g.name}
          title={g.name} onClick={() => setAvatar(artwork(g))} type="button">
          <img loading="lazy" alt="" src={portrait(artwork(g), profile.prefs.skins)} />
        </button>)}</div>
        {limit<options.length && <button type="button" className="text-button" onClick={()=>more(limit+70)}>显示更多</button>}
      </div>
      <button className="primary wide" disabled={!name.trim()}>保存</button>
    </form>
  </Modal>
}

const pageSize=36
export function Library({ profile, close }:Props) {
  const { gallery,message }=useGallery()
  const [q,search]=useState('')
  const [series,choose]=useState('all')
  const [group,setGroup]=useState('')
  const [faction,setFaction]=useState('')
  const [page,setPage]=useState(0)
  const [open,detail]=useState<number|null>(null)
  const wall=useRef<HTMLDivElement>(null)
  const groups=gallery.groups.filter(g=>g.seriesId===series)
  const entries=useMemo(() => {
    const text=q.trim().toLowerCase()
    const order=new Map(gallery.groups.map((g,i)=>[g.id,i]))
    return gallery.entries.filter(g =>
      (series==='all' || series===g.seriesId) && (!group || group===g.groupId) && (!faction || g.factionId===faction) &&
      (!text || [g.name, g.id,...g.skills.flatMap(s=>[s.name,s.description])].some(value=>value.toLowerCase().includes(text))))
      .sort((a,b)=>(order.get(a.groupId ?? '') ?? 999)-(order.get(b.groupId ?? '') ?? 999))
  },[gallery,q,series,group,faction])
  const pages=Math.max(1,Math.ceil(entries.length/pageSize))
  const start=page*pageSize
  function reset() { search('');choose('all');setGroup('');setFaction('');setPage(0) }
  useEffect(()=>{ if (wall.current) wall.current.scrollTop=0 },[page,entries])
  const current=open!==null ? entries[open] : null
  return <Modal title="武将图鉴" size="library-panel" close={close}>
    <nav className="gallery-series" aria-label="武将系列">{gallery.series.map(s=>
      <button key={s.id} title={s.description} aria-pressed={s.id===series}
        onClick={()=>{choose(s.id);setGroup('');setPage(0)}}>{s.name}</button>)}</nav>
    <header className="gallery-filters">
      <label><Search size={16}/><input type="search" aria-label="搜索武将或技能" placeholder="武将、技能或描述" value={q}
        onChange={e=>{search(e.target.value);setPage(0)}}/></label>
      {groups.length>1 && <select aria-label="系列子类" value={group} onChange={e=>{setGroup(e.target.value);setPage(0)}}>
        <option value="">全部子类</option>{groups.map(g=><option key={g.id} value={g.id}>{g.name}</option>)}
      </select>}
      <div className="faction-options">{['','wei','shu','wu','qun','jin','god'].map(id=>
        <button key={id} aria-pressed={id===faction} onClick={()=>{setFaction(id);setPage(0)}}>{factions[id] ?? '全部势力'}</button>)}</div>
      <small>{message || entries.length+' 位武将'}</small>
    </header>
    <div className="gallery-wall" ref={wall}>
      {!gallery.entries.length ? <div role="status" className="empty">{message}</div> :
        !entries.length && <div className="empty">暂无符合条件的武将<button className="text-button" onClick={reset}>清除筛选</button></div>}
      {entries.slice(start,start+pageSize).map((g,i)=><div key={g.id} className="wall-entry">
        {(i===0 || g.groupId!==entries[start+i-1]?.groupId) && <h3>{gallery.groups.find(v=>v.id===g.groupId)?.title ?? '经典将池'}</h3>}
        <button className="gallery-tile" aria-label={g.name} data-general={g.id} title={g.name+' · '+g.skills.map(s=>s.name).join(' / ')}
          onClick={()=>detail(start+i)}>
          <img loading="lazy" alt="" src={portrait(g.id,profile.prefs.skins,g.portraitKey)}/>
          <span data-faction={g.factionId}>{label(g)}</span>
          <strong>{g.name}</strong>
        </button>
      </div>)}
    </div>
    <footer className="bar gallery-paging">
      <button className="text-button" onClick={reset}>清除筛选</button>
      <div className="row"><button className="icon" aria-label="上一页" disabled={!page} onClick={()=>setPage(page-1)}><ChevronLeft/></button>
        <select value={page} aria-label="图鉴页码" onChange={e=>setPage(Number(e.target.value))}>
          {Array.from({length:pages},(_,i)=><option value={i} key={i}>第 {i+1} / {pages} 页</option>)}
        </select>
        <button className="icon" aria-label="下一页" disabled={page+1>=pages} onClick={()=>setPage(page+1)}><ChevronRight/></button>
      </div>
    </footer>
    {current && open!==null && <Details key={current.id} general={current} profile={profile}
      title={gallery.groups.find(g=>g.id===current.groupId)?.title ?? '经典将池'}
      close={()=>{setPage(Math.floor(open/pageSize));detail(null)}}
      previous={open > 0 ? ()=>detail(open-1) : undefined} next={open+1<entries.length ? ()=>detail(open+1) : undefined}/>}
  </Modal>
}

function Details({general:g,profile,title,close,previous,next}:{
  general:Entry;profile:Profile;title:string;close:()=>void;previous?:(()=>void);next?:(()=>void)
}) {
  const {prefs,update}=profile
  const own=artwork(g)
  const list=skins(own)
  const key=artKey(own)
  const saved=Math.max(0,list.findIndex(s=>s.id===(prefs.skins[g.id] ?? prefs.skins[key])))
  const [index,set]=useState(saved)
  const [tab,show]=useState('skills')
  const [voices,setVoices]=useState<Voice[]|null>(null)
  const [playing,play]=useState('')
  const audio=useRef<HTMLAudioElement|null>(null)
  const selected=list[index] ?? list[0]
  useEffect(()=>{void allVoices().then(rows=>setVoices(rows.filter(v=>v.generalKey===key)))},[key])
  useEffect(()=>{
    function stopWhenHidden() {
      if(document.hidden) { audio.current?.pause();play('') }
    }
    document.addEventListener('visibilitychange',stopWhenHidden)
    return ()=>{document.removeEventListener('visibilitychange',stopWhenHidden);audio.current?.pause()}
  },[])
  function toggle(v:Voice) {
    audio.current?.pause()
    if (v.id===playing) {play('');return}
    const sample=audio.current=new Audio(voiceUrl(v))
    sample.volume=prefs.volume
    const done=()=>{if(audio.current===sample) play('')}
    sample.onended=done
    play(v.id)
    void sample.play().catch(done)
  }
  return <Modal title="武将详情" size="large gallery-details" close={close}>
    <div className="library">
      <div className="showcase">
        <img src={selected?.url ?? portrait(own)} alt={g.name}/>
        <div className="skin-stepper">
          <button aria-label="上一张皮肤" disabled={list.length<2} onClick={()=>set((index+list.length-1)%list.length)}><ArrowLeft/></button>
          <span>{selected?.name.split('*')[0] ?? '经典形象'}<small>{index+1} / {list.length||1}</small></span>
          <button aria-label="下一张皮肤" disabled={list.length<2} onClick={()=>set((index+1)%list.length)}><ArrowRight/></button>
        </div>
      </div>
      <section className="general-copy">
        <small>{title}　{g.variant || ''}{g.playable===false?' · 仅展示':''}</small>
        <div className="general-title"><span className="tag">{label(g)}</span><h2>{g.name}</h2>
          <Heart fill="currentColor" size={16}/>{g.initialHp ? g.initialHp+'/' : ''}{g.baseHp}</div>
        <nav className="segments">{[['skills','技能'],['skins','皮肤'],['voices','台词']].map(([id,name])=>
          <button key={id} aria-pressed={tab===id} onClick={()=>{audio.current?.pause();play('');show(id)}}>{name}</button>)}</nav>
        <div className="general-reading">
          {tab==='skills' && <>{g.difference && <p className="muted">{g.difference}</p>}
            {g.skills.map(s=><p key={s.id}><b>{s.name}</b>{s.description}</p>)}</>}
          {tab==='skins' && <div className="skin-rail">{list.map((s,n)=>
            <button key={s.id} aria-pressed={n===index} onClick={()=>set(n)} title={s.name}>
              <img loading="lazy" src={s.url} alt={s.name}/><span>{s.name.split('*')[0]}</span></button>)}</div>}
          {tab==='voices' && (!voices?<LoaderCircle className="spin"/>:voices.length ? voices.map(v=>
            <button className="voice-item" key={v.id+'-'+v.skinId+v.skillName} onClick={()=>toggle(v)}>
              {playing===v.id?<Pause size={17}/>:<Volume2 size={17}/>}<span><b>{v.skillName}</b>{v.lineText||'试听台词'}<small>{v.skinName}</small></span>
            </button>) : <p className="muted">暂未收录这位武将的配音。</p>)}
        </div>
        <div className="bar">
          <button className="secondary" disabled={index===saved || !selected}
            onClick={()=>update({skins:{...prefs.skins,[key]:selected.id,[g.id]:selected.id}})}>
            {index===saved?<><Check size={16}/>已使用</>:'使用此皮肤'}</button>
          <div className="row"><button aria-label="上一位武将" className="icon" onClick={previous} disabled={!previous}><ChevronLeft/></button>
            <button aria-label="下一位武将" className="icon" onClick={next} disabled={!next}><ChevronRight/></button></div>
        </div>
      </section>
    </div>
  </Modal>
}
