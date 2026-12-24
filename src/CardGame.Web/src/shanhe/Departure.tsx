import { useEffect, useMemo, useState } from 'react'
import { Check, ChevronLeft, ChevronRight, ChevronsLeftRight, Plus, Search, Shield, X } from 'lucide-react'
import { factions, numerals, portrait } from '../art'
import { Modal } from '../Controls'
import { CardCatalog } from './CardCatalog'
import { Roster, RosterFace, eligibleRoster } from './Roster'
import type { GeneralChoice } from '../game/protocol'
import { clean, formatDate, rankRules, ranks, tierLabel, useJourney } from './api'
import { Book } from './Book'
import { Difficulty } from './Difficulty'
import type { Selection } from './protocol'
import { rewardText } from './rewardText'
import './Departure.css'

type Change = (value: Selection) => void

function CompanionGuide({ close, expanded }: { close: () => void; expanded?: boolean }) {
  const { setup, selection, available } = useJourney()
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const key = [['3', '战场', '先看敌情与战利品，再决定是否挑战。'], ['2', '奇遇', '选择一项际遇，招募队友或领取物资。'],
    ['1', '休息', '整备队伍，选择一项成长。'], ['3_2', '首领', '击败守关首领，向下一章进发。']]
  return <Modal title="规则说明" size="sh-ledger" close={close}>
    <div className="sh-guide">
      <h3>{clean(edition.name)}</h3>
      <p>挑选一名武将，带上山河册中的初始战法出征。每战胜利后可得铜币和战利品。击败第三章首领即为通关。</p>
      {edition.source && <p>完成两次奇遇后，集市和擂台开放。走满六格可挑战首领，剩余可选战斗可在本章补打。</p>}
      <details open={expanded}><summary>篇章说明 · {tierLabel(edition.source,selection.difficulty,setup)}</summary>
        <p>{rewardText(available?.introText || edition.description)}</p>
      </details>
      <details><summary>战后整备与行囊</summary>
        <p>胜利后保留剩余体力，再按难度结算回复。战法不占额外技能槽。初始手牌使用或响应后，原应弃置的牌会移出游戏。随身装备每战开局装备，战斗中仍可能被夺取。</p>
      </details>
      <p>进度会自动保存，未完成的战斗可从关卡重新挑战。下一次出征才会使用调整后的战法方案。</p>
      <div>{key.map(([icon,name,rule]) => <article key={name}><img alt="" src={'/art/Shanhe/Map/rogue_event_icon' + icon + '.png'}/>
        <div><b>{name}</b><p>{rule}</p></div></article>)}</div>
    </div>
  </Modal>
}

const overview = [
  ['广成关',2,34,63], ['大谷关',1,42.5,57], ['洛阳',10,48,45],
  ['孟津',8,55,39], ['虎牢关',4,61.5,32], ['轘辕关',5,61.5,49],
] as const
function CampaignDesk({ active }: { active: boolean }) {
  const { view: { run }, setup, profile } = useJourney()
  const general = run && setup.generals.find(g => g.id === run.playerGeneralId)
  const region = run && (run.activeChapterRouteId ? run.nodes[0]?.name.split(' · ')[0] : clean(run.chapterTitle || ''))
  return <div className="sh-desk" aria-hidden="true">
    <svg viewBox="0 0 1000 600" preserveAspectRatio="none">
      <path d="M340 378 Q384 388 425 342 T480 270 Q525 250 550 234 T615 192 M480 270 Q556 290 615 294"/>
    </svg>
    {overview.map(([name,id,x,y]) => <div key={name} className={'sh-overview-town place-' + id}
      style={{ left:x+'%', top:y+'%' }}>
      <img src={id === 10 ? '/art/shanhe-gate.png' : '/art/Shanhe/Map/city_' + id + '_8.png'} alt=""/>
      <span>{name}</span>
      {active && general && region === name && <i>
        <img src={portrait(general.id,profile.prefs.skins,general.portraitKey)} alt=""/>
      </i>}
    </div>)}
    <div className="sh-desk-seal">山河图</div>
  </div>
}

export function Gate({ prepare, resume, book, atlas, change, refreshRoster }: {
  prepare: () => void; resume: () => void; book: () => void; atlas: () => void; change: Change; refreshRoster: () => void
}) {
  const { view, setup, busy, selection, available } = useJourney()
  const { run, battle, profile, hasSave, savedAt } = view
  const [sheet, show] = useState('')
  const dismiss = () => show('')
  const records = [...profile.runRecords].sort((a,b) => b.completedAtUtc.localeCompare(a.completedAtUtc))
  const finished = run?.phase === 'Lost' || run?.phase === 'Won'
  const progress = hasSave && !finished
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const stage = run?.nodes.find(n => n.available)?.chapterNumber ?? run?.chapterNumber
  const region = run?.activeChapterRouteId ? run.nodes[0]?.name.split(' · ')[0] : run?.currentName
  const disabled = busy || !!view.codexIssue || view.settlementPending || !!battle
  const resumable = hasSave && !view.saveIssue
  const previous = <button className={progress && resumable ? 'sh-red-button' : 'sh-side-action'} onClick={resume}
    disabled={busy || !resumable}>{battle ? '返回战斗' : finished ? '查看结局' : '继续征程'}</button>
  const fresh = !battle && <button className={progress && resumable ? 'sh-side-action' : 'sh-red-button'} onClick={() => prepare()}
    disabled={disabled}>新的征程</button>
  return <section className="sh-gate">
    <CampaignDesk active={progress}/>
    <h1>诸侯伐董</h1>
    <nav className="sh-desk-tools" aria-label="出征资料">
      <button onClick={() => show('roster')} disabled={busy}><i className="sh-tool helmet"/>将池</button>
      <button onClick={() => show('guide')}><i className="sh-tool bamboo"/>规则说明</button>
      <button onClick={() => show('cards')}><i className="sh-tool cards"/>卡牌图鉴</button>
      <button onClick={atlas}><i className="sh-tool swords"/>战法图鉴</button>
      <button onClick={() => show('tasks')}><i className="sh-tool orders"/>任务</button>
    </nav>
    <button className="sh-recent-runs" onClick={() => show('history')}>
      <b>征程记录</b>
      {records.length ? <>
        {records.slice(0,4).map(row => <span key={row.expeditionKey}>
          <strong>{row.playerGeneralName}</strong><em>{row.won ? '通关' : row.battles + ' 战'}</em>
        </span>)}
        <small>通关 {records.filter(row => row.won).length} 次</small>
      </> : <small>尚无战绩</small>}
      <small>全部记录 <ChevronRight/></small>
    </button>
    <button className="sh-open-book" onClick={book} aria-label="山河册" disabled={!!battle}>
      <i className="sh-tool atlas"/><strong>山河册</strong><small>{profile.books} 图册</small>
    </button>
    <button className="sh-desk-tier" onClick={() => show('level')} disabled={!!battle} aria-label="选择难度">
      难度 · <b>{tierLabel(edition.source,selection.difficulty,setup)}</b><ChevronsLeftRight/>
    </button>
    <footer>
      {progress && resumable ? <div className="sh-bookmark" title={savedAt ? formatDate(savedAt) : ''}>
        {run ? [run.playerName, '第 ' + (stage || 1) + ' 章',region].filter(Boolean).join('　') : '上次征程'}</div> :
        <div className="sh-bookmark">{clean(edition.name)}{available && '　·　初始铜币 ' + available.startingGold}</div>}
      <div className="sh-gate-actions">
        {progress && resumable ? <>{previous}{fresh}</> : <>{fresh}{hasSave && previous}</>}
      </div>
    </footer>
    {sheet === 'guide' && <CompanionGuide close={dismiss}/>}
    {sheet === 'roster' && <Roster close={dismiss} applied={refreshRoster}/>}
    {sheet === 'cards' && <Modal title="卡牌图鉴" size="sh-ledger large sh-cards" close={dismiss}><CardCatalog/></Modal>}
    {sheet === 'level' && <Difficulty close={dismiss} change={change}/>}
    {(sheet === 'tasks' || sheet === 'history') && <Book close={dismiss} initialTab={sheet === 'tasks' ? 1 : 2}/>}
  </section>
}

// The five standard slots must represent different characters, even across editions.
export function candidates(generals: GeneralChoice[]) {
  const pool = eligibleRoster(generals)
  const result: GeneralChoice[] = []
  const seen = new Set<string>()
  while (pool.length && result.length < 5) {
    const index = Math.floor(Math.random() * pool.length)
    const item = pool[index]
    pool[index] = pool[pool.length - 1]
    pool.pop()
    const id = item.characterId ?? item.id
    if (!seen.has(id)) result.push(item)
    seen.add(id)
  }
  return result
}

function PortraitCard({ hero }: { hero: GeneralChoice }) {
  const faction = hero.factionId ?? ''
  return <span className="sh-candidate" data-faction={faction}>
    <RosterFace hero={hero}/>
    <i>{factions[faction] || '将'}</i>
    <b className={hero.name.length > 5 ? 'dense' : ''}>{hero.name}</b>
    <span className="sh-candidate-life" aria-label={'基础体力 ' + hero.baseHp}>
      {hero.baseHp > 6 ? '×' + hero.baseHp : Array.from({length:hero.baseHp}, (_,i) => <span key={i}/>)}
    </span>
  </span>
}

export function Prepare({ setSelection, book, atlas, roster, start, cancel }: {
  setSelection: Change; book: () => void; atlas: () => void; roster: GeneralChoice[]
  start: (id: string, rank: number) => void; cancel: () => void
}) {
  const { view, busy, setup, selection, available } = useJourney()
  const [free, setFree] = useState(false)
  const [draft, setDraft] = useState(roster)
  const [swap, setSwap] = useState<number>()
  const families = useMemo(() => {
    const variants = new Map<string, GeneralChoice[]>()
    for (const h of eligibleRoster(setup.generals)) {
      if (!h.characterId) continue
      const group = variants.get(h.characterId) ?? []
      group.push(h)
      variants.set(h.characterId, group)
    }
    return variants
  }, [setup.generals])
  const [filter, setFilter] = useState('')
  const [page, setPage] = useState(0)
  const [general, choose] = useState<GeneralChoice>()
  const [rank, setRank] = useState(1)
  const [sheet, show] = useState('')
  useEffect(() => {
    const escape = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !e.repeat && !busy && !document.querySelector('dialog[open]')) cancel()
    }
    window.addEventListener('keydown', escape)
    return () => window.removeEventListener('keydown', escape)
  }, [busy, cancel])
  const dismiss = () => show('')
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const heroes = useMemo(() => {
    if (!free) return draft
    const term = filter.trim().toLowerCase()
    return term ? setup.generals.filter(g => g.name.toLowerCase().includes(term) ||
      g.skills.some(s => s.name.includes(term)) || g.id.toLowerCase().includes(term)) : setup.generals
  }, [free, draft, setup.generals, filter])
  const choices = heroes.slice(page * 8, page * 8 + 8)
  const pages = Math.max(1, Math.ceil(heroes.length / 8))
  const plan = view.profile.loadoutPlans.find(p => p.id === view.profile.selectedLoadoutPlanId)!
  const tier = edition.source ? setup.tiers.find(t => t.sourceId === selection.difficulty) : null
  const switchRoster = () => {
    if (free && general && !draft.includes(general)) choose(undefined)
    setFree(!free); setFilter(''); setPage(0)
  }
  const planned = plan.equippedTacticIds.filter(id => id && available?.tactics.some(t => t.id === id)).length
  return <section className="sh-prep">
    <header><h1>选将</h1><button aria-label="取消选将" disabled={busy} onClick={cancel}><X/></button></header>
    <aside className="sh-general">
      <h2>{general?.name || '选择武将'}</h2>
      <div className="sh-general-card">{general ? <PortraitCard hero={general}/> : <b>选将中</b>}</div>
      {general && <div className="sh-skills" key={general.id}>
        <div><Shield size={15}/>基础体力 {general.baseHp}</div>
        {general.skills.map(s => <p key={s.id || s.name}><b>{s.name}</b>　{rewardText(s.description)}</p>)}
      </div>}
    </aside>
    <div className="sh-hero-choice">
      <div className="sh-candidates">
        {free && <div className="sh-find">
          <button className="sh-link" onClick={switchRoster}>返回候选</button>
          <Search size={16}/><input type="search" aria-label="搜索武将" placeholder="搜索武将、技能或编号" value={filter}
            onChange={e => { setFilter(e.target.value); setPage(0) }}/>
          <button className="icon" aria-label="上一页" disabled={!page} onClick={() => setPage(page - 1)}><ChevronLeft/></button>
          <small>{page + 1} / {pages}</small>
          <button className="icon" aria-label="下一页" disabled={page + 1 >= pages} onClick={() => setPage(page + 1)}><ChevronRight/></button>
        </div>}
        <div className={'sh-recruits' + (free ? ' full' : '')}>
          {choices.map((h,i) => <div key={h.id} className="sh-hero-position">
            <button data-general={h.id} aria-pressed={general === h} aria-label={h.name}
              title={h.name + (h.variant ? ' · ' + h.variant : '')} onClick={() => choose(h)}>
              <PortraitCard hero={h}/>{general === h && <Check/>}
            </button>
            {!free && (families.get(h.characterId || '')?.length ?? 0) > 1 &&
              <button className="sh-swap" aria-label={'换将 · ' + h.name} onClick={() => setSwap(i)}>换将</button>}
          </div>)}
          {!choices.length && <p>没有匹配的武将。</p>}
        </div>
        {!free && <button className="sh-free-pick" onClick={switchRoster}><Plus/>自选武将</button>}
      </div>
      <div className="sh-prep-options">
        <div className="sh-prep-config">
          <button className="sh-plan" onClick={book} title={'战法方案 · ' + plan.name}>
            <span>山河册 · {plan.name}</span><ChevronsLeftRight/></button>
          <button className="sh-plan" onClick={() => show('level')} aria-label="选择难度">
            <span>难度 · {tierLabel(edition.source,selection.difficulty,setup)}</span><ChevronsLeftRight/></button>
          <small>战法 {planned} / 6　{available && '铜币 ' + available.startingGold + '　技能槽 ' + available.extraSkillSlots}</small>
          <small className={tier?.description ? undefined : 'sh-edition-name'}>{tier?.description || clean(edition.name)}</small>
        </div>
        <div className="sh-editions">{setup.editions.map(e =>
          <button key={e.id} aria-pressed={e.id === edition.id} disabled={busy}
            onClick={() => { if (edition.id !== e.id) setSelection({ edition:e.id, difficulty:1 }) }}>{clean(e.name)}</button>)}
        </div>
        <div className="sh-ranks">
          <b>将阶</b>
          {ranks.map((title, i) => <button key={title} aria-label={numerals[i] + '阶 · ' + title}
            title={rankRules[i]} aria-pressed={rank === i + 1} onClick={() => setRank(i + 1)}>{numerals[i]}阶</button>)}
          <button onClick={atlas}>战法图鉴</button>
          <button onClick={() => show('rules')}>篇章说明</button>
        </div>
        <small className="sh-rank-note">{ranks[rank-1]}　{rankRules[rank-1]}</small>
      </div>
      <footer>
        <button className="sh-red-button" disabled={busy || !available || !general} aria-label="确认出征"
          onClick={() => {
            if (!general) return
            if (view.hasSave) show('replace')
            else start(general.id, rank)
          }}>确　定</button>
      </footer>
    </div>
    {swap != null && <Modal title="换将" size="sh-ledger sh-variants" close={() => setSwap(undefined)}>
      <div>{families.get(draft[swap].characterId!)?.map(h =>
        <button key={h.id} data-general={h.id} aria-pressed={h === draft[swap]}
          onClick={() => {
            setDraft(draft.map((original,i) => i === swap ? h : original))
            choose(h)
            setSwap(undefined)
          }}>
          <PortraitCard hero={h}/>
          <span>{h.variant || h.rosterCategory || h.name}</span>
          <small>{h.skills.map(s => s.name).join(' · ')}</small>
        </button>)}</div>
    </Modal>}
    {sheet === 'rules' && <CompanionGuide close={dismiss} expanded/>}
    {sheet === 'level' && <Difficulty close={dismiss} change={setSelection}/>}
    {sheet === 'replace' && general && <Modal title="替换上次征程" size="sh-ledger" close={dismiss}>
      <p>将以{general.name}开始新征程。上次征程会被替换，山河册和历次战绩会保留。</p>
      <p className="sh-notes">如需保留原存档，可先在存档管理中导出。</p>
      <button className="primary wide" disabled={busy} onClick={() => { dismiss(); start(general.id, rank) }}>替换并出征</button>
    </Modal>}
  </section>
}
