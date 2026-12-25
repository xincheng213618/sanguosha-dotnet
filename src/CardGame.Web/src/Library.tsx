import { useEffect, useMemo, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, Search, SlidersHorizontal } from 'lucide-react'
import { Modal } from './Controls'
import { portrait, factions } from './art'
import type { GeneralChoice } from './game/protocol'
import type { Profile } from './preferences'
import { api, request } from './transport'
import { GeneralDetails, PortraitMarks } from './GeneralDetails'
import './library.css'
import './gallery.css'
export { Rules } from './Rules'

export type Entry = GeneralChoice & { seriesId?:string; groupId?:string; initialHp?:number;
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

const pageSize = 36
const featured = [
  'classic:sun-quan', 'classic:sun-ce', 'ol:zhang-xing-cai', 'classic:guo-huai', 'ol:sp-ma-chao',
  'boundary:guan-xing-zhang-bao', 'classic:zhang-xiu', 'classic:lu-kang', 'boundary:xu-sheng', 'classic:guan-yu',
]
const newGenerals = [
  'card:kong-rong', 'card:tian-feng', 'card:cai-mao-zhang-yun', 'card:dong-cheng',
  'card:zhang-xuan', 'card:xiang-lang', 'card:zhao-ang', 'card:bian-yue',
]
const featuredOrder = new Map([...featured,...newGenerals].map((id, index) => [id, index]))

function SeriesTabs({ series, active, select }: {
  series: Gallery['series']; active: string; select: (id: string) => void
}) {
  const ref = useRef<HTMLElement>(null)
  const tabs = series.flatMap(s => s.id === 'all'
    ? [s, { id:'featured', name:'推荐', description:'推荐武将' }] : [s])
  function scroll(step:number) {
    const strip = ref.current!
    strip.scrollBy({ left: strip.clientWidth * .8 * step, behavior:'smooth' })
  }
  useEffect(() => {
    ref.current?.querySelector('button[aria-pressed=true]')?.scrollIntoView({ block:'nearest', inline:'nearest' })
  }, [active])
  return <div className="gallery-editions">
    <button aria-label="向左浏览系列" onClick={() => scroll(-1)}><ChevronLeft/></button>
    <nav className="gallery-series archive-tabs" aria-label="武将系列" ref={ref}>
      {tabs.map(s => <button key={s.id} title={s.description} aria-pressed={s.id === active}
        onClick={() => select(s.id)}>{s.name}</button>)}
    </nav>
    <button aria-label="向右浏览系列" onClick={() => scroll(1)}><ChevronRight/></button>
  </div>
}

export function Library({ profile, close, initial }: Props & {initial?:string}) {
  const { gallery,message } = useGallery()
  const [q, search] = useState('')
  const [series, choose] = useState('all')
  const [group, setGroup] = useState('')
  const [faction, setFaction] = useState('')
  const [page, setPage] = useState(0)
  const [open, detail] = useState<number|null>(null)
  const [filter, showFilter] = useState(false)
  const wall = useRef<HTMLDivElement>(null)
  const bar = useRef<HTMLDivElement>(null)
  const groups = gallery.groups.filter(g => g.seriesId === series)
  const recommended = series === 'featured'
  const entries = useMemo(() => {
    const text = q.trim().toLowerCase()
    const order = new Map(gallery.groups.map((g, i) => [g.id,i]))
    function rank(g:Entry) {
      return recommended ? featuredOrder.get(g.id) ?? 999 : order.get(g.groupId ?? '') ?? 999
    }
    return gallery.entries.filter(g =>
      (recommended ? featuredOrder.has(g.id) : series === 'all' || series === g.seriesId) &&
      (!group || group === g.groupId) && (!faction || g.factionId === faction) &&
      (!text || [g.name, g.id, ...g.skills.flatMap(s => [s.name,s.description])].some(value => value.toLowerCase().includes(text))))
      .sort((a,b) => rank(a)-rank(b))
  }, [gallery,q,series,group,faction,recommended])
  const pages = Math.max(1,Math.ceil(entries.length/pageSize))
  const start = page*pageSize
  function reset() { search(''); choose('all'); setGroup(''); setFaction(''); setPage(0); showFilter(false) }
  function section(g: Entry) {
    return gallery.groups.find(v => v.id === g.groupId)?.title ?? (g.id.startsWith('custom:') ? '自定义' : '经典将池')
  }
  function wallSection(g: Entry) {
    return recommended ? (newGenerals.includes(g.id) ? '新品武将' : '推荐武将') : section(g)
  }
  useEffect(() => { if (wall.current) wall.current.scrollTop = 0 }, [page,entries])
  useEffect(() => {
    if (!filter) return
    const outside = (e:PointerEvent) => { if (!bar.current?.contains(e.target as Node)) showFilter(false) }
    const escape = (e:KeyboardEvent) => { if (e.key === 'Escape') { e.preventDefault(); showFilter(false) } }
    document.addEventListener('pointerdown', outside)
    document.addEventListener('keydown', escape)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('keydown', escape)
    }
  }, [filter])
  const current = open !== null ? entries[open] : null
  const [jump, setJump] = useState(initial)
  useEffect(() => {
    if (!jump || !entries.length) return
    const i = entries.findIndex(g => g.id === jump)
    setJump(undefined)
    if (i >= 0) { setPage(Math.floor(i / pageSize)); detail(i) }
  },[jump,entries])
  const [openVoices, autoOpen] = useState(!!initial)
  return <Modal title="武将列表" size="archive-dialog library-panel" close={close} quickSettings={current ? undefined : profile}>
    <SeriesTabs series={gallery.series} active={series} select={id => {
      choose(id); setGroup(''); setPage(0); showFilter(false)
    }}/>
    <div className="gallery-wall" ref={wall}>
      {!gallery.entries.length ? <div role="status" className="empty">{message}</div> :
        !entries.length && <div className="empty">暂无符合条件的武将<button className="text-button" onClick={reset}>清除筛选</button></div>}
      {entries.slice(start, start+pageSize).map((g,i) => <div key={g.id} className="wall-entry">
        {(i === 0 || wallSection(g) !== wallSection(entries[start+i-1])) &&
          <h3>{wallSection(g)}</h3>}
        <button className="gallery-tile" aria-label={g.name} data-general={g.id}
          title={g.name+' · '+g.skills.map(s => s.name).join(' / ')}
          onClick={() => { detail(start+i); showFilter(false) }}>
          <img loading="lazy" decoding="async" alt="" src={portrait(g.id,profile.prefs.skins,g.portraitKey)}/>
          <PortraitMarks general={g}/>
        </button>
      </div>)}
    </div>
    <footer className="gallery-paging">
      <div className="gallery-pages">
        <button aria-label="上一页" disabled={!page} onClick={() => setPage(page-1)}><ChevronLeft/></button>
        <select value={page} aria-label="图鉴页码" onChange={e => setPage(Number(e.target.value))}>
          {Array.from({length:pages},(_,i) => <option value={i} key={i}>第 {i+1} / {pages} 页</option>)}
        </select>
        <button aria-label="下一页" disabled={page+1 >= pages} onClick={() => setPage(page+1)}><ChevronRight/></button>
        <small role="status">{message || entries.length+' 位武将'}</small>
      </div>
      <div className="gallery-filters" ref={bar}>
        <button aria-label="筛选" className="filter-button" aria-expanded={filter}
          onClick={() => showFilter(!filter)}><SlidersHorizontal/>{factions[faction] || '筛选'}</button>
        {filter && <div className="gallery-filter-menu">
          {groups.length>1 && <select aria-label="系列子类" value={group} onChange={e => {setGroup(e.target.value); setPage(0)}}>
            <option value="">全部子类</option>{groups.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}
          </select>}
          <div className="faction-options">{['','wei','shu','wu','qun','jin','god'].map(id =>
            <button key={id} aria-pressed={id === faction} onClick={() => {setFaction(id); setPage(0); showFilter(false)}}>
              {factions[id] ?? '全部势力'}
            </button>)}</div>
        </div>}
        <label><input type="search" aria-label="搜索武将或技能" placeholder="武将、技能或描述" value={q}
          onChange={e => {search(e.target.value); setPage(0)}}/><Search size={17}/></label>
        <button className="archive-link" onClick={reset}>清除筛选</button>
      </div>
    </footer>
    {current && open!==null && <GeneralDetails key={current.id} general={current} profile={profile}
      openVoices={openVoices && current.id === initial} onVoiceOpen={() => autoOpen(false)}
      title={section(current)} entries={gallery.entries}
      close={() => {setPage(Math.floor(open/pageSize)); detail(null)}}
      previous={open > 0 ? () => detail(open-1) : undefined} next={open+1 < entries.length ? () => detail(open+1) : undefined}/>}
  </Modal>
}
