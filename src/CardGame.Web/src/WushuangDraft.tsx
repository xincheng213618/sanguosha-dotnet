import { useEffect, useRef, useState, type CSSProperties } from 'react'
import { ChevronLeft, ChevronRight, CircleHelp, Search } from 'lucide-react'
import { portrait } from './art'
import { Modal } from './Controls'
import { factionName, factions } from './game/board'
import type { GeneralChoice, LanAction } from './game/protocol'
import { rosterChoices, type GeneralOffer } from './game/roster'
import type { Decision } from './game/useDecision'
import type { Preferences } from './preferences'
import { api } from './transport'
import adviser from './wushuang/adviser.webp'
import './WushuangDraft.css'

function GeneralInfo({ general, close }: { general: GeneralChoice; close: () => void }) {
  return <Modal size="ws-general-info" title={general.name} close={close}>
    <p>{factionName(general.factionId)}　{general.variant || general.rosterCategory}　体力 {general.baseHp}</p>
    {general.skills.map(s => <p key={s.id ?? s.name}><b>{s.name}</b>{s.description}</p>)}
  </Modal>
}

function portraitName(g: GeneralChoice) {
  return [g.name, g.variant, factionName(g.factionId), '体力 ' + g.baseHp, g.skills.map(s => s.name).join('、')].filter(Boolean).join('　')
}

function GeneralFace({ general:g, prefs, compact=false }: { general:GeneralChoice; prefs:Preferences; compact?:boolean }) {
  const [name,edition] = g.name.replace(/（([^（）]+)）$/, '·$1').split('·')
  return <>
    <img src={portrait(g.id,prefs.skins,g.portraitKey)} alt="" decoding={compact ? 'async' : 'auto'}/>
    <strong>{factionName(g.factionId)}</strong>
    <span className="health ws-hp" role="img" aria-label={'体力 ' + g.baseHp}>
      {compact || g.baseHp > 5 ? <><i className="lit"/>{g.baseHp}</> :
        Array.from({length:g.baseHp},(_,i) => <i key={i} className="lit"/>)}
    </span>
    <b style={{'--letters':name.length} as CSSProperties}>{name}</b>
    {(edition || g.variant) && <small>{edition || g.variant}</small>}
  </>
}

const pageSize = 36
function ordered(values:string[], first:string[]) {
  const all = new Set(values)
  return [...first.filter(id => all.delete(id)), ...all]
}

function Pool({ roster, prefs, close, d, choose }: {
  roster: GeneralChoice[]; prefs: Preferences; close: () => void; d: Decision; choose?: (id: string) => void
}) {
  const [word, search] = useState('')
  const [series, filter] = useState('')
  const [faction, pick] = useState('')
  const [page, turn] = useState(0)
  const [inspect, show] = useState<GeneralChoice>()
  const grid = useRef<HTMLDivElement>(null)
  const selected = choose ? d.selectedAction?.general : undefined
  const editions = ordered(roster.flatMap(g => g.rosterCategory ?? []), ['标准','神话再临','一将成名','界','SP','谋'])
  const sides = ordered(roster.flatMap(g => g.factionId ?? []), Object.keys(factions))
  const q = word.trim().toLowerCase()
  const results = roster.filter(g => (!series || g.rosterCategory === series) && (!faction || g.factionId === faction) &&
    (!q || [g.name,g.variant,g.id,...g.skills.flatMap(s => [s.name,s.description])].some(s => s?.toLowerCase().includes(q))))
  const pages = Math.max(1, Math.ceil(results.length / pageSize))
  const visible = results.slice(page * pageSize,(page + 1) * pageSize)
  function reset(n=0) {
    if (selected) d.clear()
    turn(n)
    grid.current?.scrollTo(0,0)
  }
  return <section className="ws-pool" aria-label="单骑将池">
    <header>
      <button className="ws-wood" disabled={d.disabled} onClick={close}><ChevronLeft/>返回候选</button>
      <h2>单骑无双 · 将池</h2>
      <label className="draft-filter"><Search/>
        <input aria-label="搜索武将或技能" value={word} type="search" placeholder="武将或技能"
          onChange={e => { search(e.target.value); reset() }}/>
      </label>
    </header>
    <nav aria-label="筛选势力" className="ws-sides">{['', ...sides].map(id => <button key={id}
      aria-pressed={id === faction} onClick={() => { pick(id);reset() }}>{factionName(id) || '全部'}</button>)}</nav>
    <nav aria-label="筛选系列" className="ws-series">{['', ...editions].map(label => <button key={label}
      aria-pressed={label === series} onClick={e => {
        filter(label); reset(); e.currentTarget.scrollIntoView({block:'nearest',inline:'nearest'})
      }}>{label || '全部'}</button>)}</nav>
    <div className="ws-grid" ref={grid}>
      {visible.map(g => <button key={g.id} className="candidate" data-faction={g.factionId}
        aria-label={g.variant ? g.name + ' ' + g.variant : g.name} disabled={d.disabled} aria-pressed={choose ? selected?.id === g.id : undefined}
        title={portraitName(g)} onClick={() => choose ? choose(g.id) : show(g)}>
        <GeneralFace general={g} prefs={prefs} compact/>
      </button>)}
      {!results.length && <button className="ws-empty" onClick={() => { search(''); pick(''); filter(''); reset() }}>
        没有匹配的武将，清空筛选
      </button>}
    </div>
    <footer>
      <div className="ws-pages">
        <button aria-label="上一页武将" disabled={!page} onClick={() => reset(page - 1)}><ChevronLeft/></button>
        {page + 1} / {pages}
        <button aria-label="下一页武将" disabled={page + 1 >= pages} onClick={() => reset(page + 1)}><ChevronRight/></button>
      </div>
      {selected ? <button className="ws-inspect" title={portraitName(selected)} onClick={() => show(selected)}>
        <b>{selected.name}</b><span>{selected.skills.map(s => s.name).join('　')}</span><CircleHelp/>
      </button> : <p>{results.length} 名武将{!choose && '　仅供查阅'}</p>}
      {choose && <button className="deploy ws-red" disabled={!d.canConfirm} onClick={d.confirm}>确认出征</button>}
    </footer>
    {inspect && <GeneralInfo general={inspect} close={() => show(undefined)}/>}
  </section>
}

// A multiplayer room publishes only private candidates. Browsing the public list
// must never produce an action handle or replace the player's pending selection.
function BrowsePool({ mode, prefs, close, d }: {
  mode:string; prefs:Preferences; close:()=>void; d:Decision
}) {
  const [roster, update] = useState<GeneralChoice[]>()
  const [failed, fail] = useState(false)
  useEffect(() => {
    let active = true
    api.modeGenerals(mode).then(all => { if (active) update(all) }).catch(() => { if (active) fail(true) })
    return () => { active = false }
  },[mode])
  if (!roster) return <div className="ws-panel"><p>{failed ? '将池暂时无法读取' : '正在查阅将池…'}</p>
    <button className="ws-wood" onClick={close}>返回候选</button></div>
  return <Pool {...{roster, prefs, close, d}}/>
}

export function WushuangDraft({ d, prefs, first, mode }: {
  d:Decision; prefs:Preferences; first:boolean; mode:string
}) {
  const [versions, update] = useState(new Map<string,string>())
  const [info, show] = useState<GeneralChoice>()
  const [browse, open] = useState(false)
  const root = useRef<HTMLElement>(null)
  const action = d.options.find(a => a.kind === 'RequestGeneralRoster')
  const offers = d.options.filter((a): a is GeneralOffer => !!a.general)
  const selected = d.selectedAction?.general
  const choices = action?.fullRoster === false ? [] : rosterChoices(offers,d.prompt?.choices ?? [],versions,'','','').list
  const current = selected ?? choices[0]?.action.general
  useEffect(() => {
    function shortcut(e:KeyboardEvent) {
      if (e.repeat || e.ctrlKey || e.metaKey || e.altKey || e.isComposing || document.querySelector('dialog[open]') ||
        (e.target instanceof HTMLElement && e.target.closest('input,select,textarea'))) return
      if (browse && (e.key === 'Escape' || e.key === 'Enter')) {
        e.stopPropagation()
        if (e.key === 'Enter') return
        e.preventDefault()
        open(false)
      }
      if (!/^[1-9]$/.test(e.key)) return
      const button = root.current?.querySelectorAll<HTMLButtonElement>('.candidate:enabled')[Number(e.key)-1]
      if (button) { e.preventDefault(); button.click(); button.focus() }
    }
    window.addEventListener('keydown',shortcut,true)
    return () => window.removeEventListener('keydown',shortcut,true)
  },[browse])

  return <section className="draft ws-draft" ref={root} aria-label="选择武将">
    {action?.fullRoster === false ? <Pool d={d} prefs={prefs} roster={offers.map(a => a.general)}
      choose={id => {
        const entry = offers.find(a => a.general.id === id)
        if (entry) d.selectAction(entry.id)
      }} close={() => d.submitAction(action.id)}/> :
      browse ? <BrowsePool {...{d,prefs,mode}} close={() => open(false)}/> :
      <div className="ws-panel ws-offers">
        <div className="ws-picks" style={{'--count':choices.length} as CSSProperties}>
          {choices.map(({action:a,family,versions:variants}) => {
            const g = a.general
            const active = selected?.id === g.id
            return <article key={family} data-faction={g.factionId}>
              <button className="candidate" aria-label={g.name} aria-pressed={active} title={portraitName(g)}
                disabled={d.disabled} onClick={() => d.selectAction(a.id)}>
                <GeneralFace general={g} prefs={prefs}/>
              </button>
              {active && <button className="deploy" disabled={!d.canConfirm} onClick={d.confirm}>确认出征</button>}
              {variants.length > 1 && <nav className="edition-chooser" aria-label="切换武将版本">
                <button className="ws-wood" disabled={d.disabled} title={'切换版本 · ' + variants.map(e => e.general.variant || e.general.name).join('、')} onClick={() => {
                  const next = variants[(variants.indexOf(a) + 1) % variants.length]
                  update(old => new Map(old).set(family,next.general.id))
                  d.selectAction(next.id)
                }}>换将</button>
              </nav>}
            </article>
          })}
        </div>
        <p role="status">你是<b>{first ? '先手' : '后手'}</b>，{selected ? '已选 ' + selected.name : '请选择武将'}</p>
        <div className="ws-options">
          <button className="ws-wood" disabled={d.disabled} onClick={() => action ? d.submitAction(action.id) : open(true)}>
            {action?.label ?? '查看将池'}</button>
          {current && <button className="ws-wood" onClick={() => show(current)}>武将详情</button>}
        </div>
        {info && <GeneralInfo general={info} close={() => show(undefined)}/>}
      </div>}
  </section>
}

export function WushuangOpening({d,count,first,reroll,confirm}: {
  d:Decision; count:number; first?:number; reroll?:LanAction; confirm?:LanAction
}) {
  return <div className="decision opening-hand ws-opening" aria-label="当前操作" data-prompt="OpeningHand">
    <div className="ws-panel">
      <img src={adviser} alt="" draggable={false}/>
      <h2>手气卡</h2>
      <p>是否更换当前手牌？</p>
      {first != null && <button className="ws-by-name" disabled={d.disabled} onClick={() => d.selectCard(first)}>按牌名换牌</button>}
      <aside><strong>{count}</strong>起手牌</aside>
      <div className="ws-options">
        {reroll && <button className="ws-red" disabled={d.disabled} onClick={() => d.submitAction(reroll.id)}>重新发牌</button>}
        {confirm && <button className="ws-red" disabled={d.disabled} onClick={() => d.submitAction(confirm.id)}>确定起手牌</button>}
      </div>
    </div>
  </div>
}
