import { useMemo, useState } from 'react'
import { ArrowRight, BookOpen, Castle, Check, ChevronLeft, ChevronRight, Compass, Flag, Search, ScrollText, Shield, Swords } from 'lucide-react'
import { factions, numerals, portrait } from '../art'
import { Modal } from '../Controls'
import type { GeneralChoice } from '../game/protocol'
import { clean, formatDate, rankRules, ranks, tierLabel, useJourney } from './api'
import type { Selection } from './protocol'

export function Gate({ prepare, resume, book }: { prepare: () => void; resume: () => void; book: () => void }) {
  const { view, busy, setup } = useJourney()
  const { run, battle, profile, hasSave, savedAt } = view
  const finished = run?.phase === 'Lost' || run?.phase === 'Won'
  const resumeLabel = battle ? '返回战斗' : finished ? '查看结局' : '继续征程'
  return <section className="sh-gate">
    <div className="sh-citadel" aria-hidden="true"><img src="/art/shanhe-gate.png" alt=""/></div>
    <div className="sh-intro">
      <div className="sh-kicker"><Flag size={17}/> 诸侯伐董</div>
      <h1>山河图</h1>
      <p>择一将入关，访奇遇，集战法，破重围。</p>
      {hasSave && <div className="sh-bookmark">
        <ScrollText/>
        <div><b>{run ? [run.playerName, run.chapterTitle || run.currentName || '初入山河',
          tierLabel(!!run.sourceDifficultyId, run.difficulty, setup)].join(' · ') : '上次征程'}</b>
          <small>{view.saveIssue || (savedAt && '保存于 ' + formatDate(savedAt))}</small>
        </div>
      </div>}
      <div className="sh-gate-actions">
        {hasSave && <button className={finished && !battle ? 'secondary' : 'primary'} onClick={resume}
          disabled={busy || !!view.saveIssue}><Compass size={19}/>{resumeLabel}</button>}
        {!battle && <button className={!hasSave || finished ? 'primary' : 'secondary'}
          onClick={prepare} disabled={busy || !!view.codexIssue || view.settlementPending}>新的征程<ArrowRight size={19}/></button>}
      </div>
      <button className="sh-open-book" onClick={book} aria-label="山河册" disabled={!!battle}><BookOpen size={20}/>山河册
        <small>{profile.books} 图册　{profile.runRecords.length} 次征程</small><ChevronRight size={17}/></button>
    </div>
  </section>
}

// The five standard slots must represent different characters, even across editions.
export function candidates(generals: GeneralChoice[]) {
  const pool = [...generals]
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

export function Prepare({ setSelection, book, atlas, roster, start }: {
  setSelection: (value: Selection) => void; book: () => void; atlas: () => void; roster: GeneralChoice[]
  start: (id: string, rank: number) => void
}) {
  const { view, busy, setup, selection, available, profile } = useJourney()
  const [free, setFree] = useState(false)
  const [filter, setFilter] = useState('')
  const [page, setPage] = useState(0)
  const [general, choose] = useState(roster[0])
  const [rank, setRank] = useState(1)
  const [confirm, setConfirm] = useState(false)
  const [rules, setRules] = useState(false)
  const edition = setup.editions.find(e => e.id === selection.edition)!
  const heroes = useMemo(() => {
    if (!free) return roster
    const term = filter.trim().toLowerCase()
    return term ? setup.generals.filter(g => g.name.toLowerCase().includes(term) ||
      g.skills.some(s => s.name.includes(term)) || g.id.toLowerCase().includes(term)) : setup.generals
  }, [free, roster, setup.generals, filter])
  const choices = heroes.slice(page * 8, page * 8 + 8)
  const pages = Math.max(1, Math.ceil(heroes.length / 8))
  const plan = view.profile.loadoutPlans.find(p => p.id === view.profile.selectedLoadoutPlanId)!
  const tier = edition.source ? setup.tiers.find(t => t.sourceId === selection.difficulty) : null
  const levels = edition.source ? setup.tiers.map(t => t.sourceId) : [1, 2, 3]
  const pick = (item: GeneralChoice) => choose(item)
  return <section className="sh-prep">
    <aside className="sh-settings">
      <div className="sh-kicker">出征准备</div>
      <h1>诸侯伐董</h1>
      <div className="sh-editions">
        {setup.editions.map(e => <button key={e.id} className={e.id === edition.id ? 'chosen' : ''}
          aria-pressed={e.id === edition.id} onClick={() => setSelection({ edition: e.id, difficulty: 1 })}>
          <Castle size={17}/>{clean(e.name)}{e.id === edition.id && <Check size={16}/>}</button>)}
      </div>
      <div className="bar"><b>难度</b><div className="tools">
        <button className="sh-link" onClick={atlas}>战法图鉴</button>
        <button className="sh-link" onClick={() => setRules(true)}>篇章说明</button>
      </div></div>
      <select aria-label="难度" value={selection.difficulty} onChange={event =>
        setSelection({ ...selection, difficulty: Number(event.target.value) })}>
        {levels.map(level => <option value={level} key={level}>{tierLabel(edition.source, level, setup)}</option>)}
      </select>
      {tier?.description && <p className="sh-notes">{tier.description}</p>}
      <b>武将阶级</b>
      <div className="sh-ranks">{ranks.map((title, i) => <button key={title}
        aria-label={numerals[i] + '阶 · ' + title} aria-pressed={rank === i + 1}
        onClick={() => setRank(i + 1)}>{numerals[i]}阶</button>)}</div>
      <p className="sh-notes"><strong>{ranks[rank - 1]}</strong>　{rankRules[rank - 1]}</p>
      <button className="sh-plan" onClick={book}>
        <BookOpen size={22}/><span>战法方案 · {plan.name}
          <small>已配备 {plan.equippedTacticIds.filter(Boolean).length} / 6　{view.profile.books} 图册</small>
        </span><ChevronRight size={17}/>
      </button>
      {available && <small>初始铜币 {available.startingGold}　额外技能栏 {available.extraSkillSlots}</small>}
    </aside>
    <div className="sh-hero-choice">
      <header className="bar"><h2>{free ? '自选武将' : '点将出征'}</h2>
        <button className="secondary" onClick={() => {
          if (free && !roster.includes(general)) choose(roster[0])
          setFree(!free); setFilter(''); setPage(0)
        }}>{free ? '返回候选' : '自选武将'}</button>
      </header>
      {free && <div className="sh-find">
        <Search size={17}/><input type="search" aria-label="搜索武将" placeholder="搜索武将或技能名" value={filter}
          onChange={e => { setFilter(e.target.value); setPage(0) }}/>
        <button className="icon" aria-label="上一页" disabled={!page} onClick={() => setPage(page - 1)}><ChevronLeft/></button>
        <small>{page + 1} / {pages}</small>
        <button className="icon" aria-label="下一页" disabled={page + 1 >= pages} onClick={() => setPage(page + 1)}><ChevronRight/></button>
      </div>}
      <div className={'sh-recruits' + (free ? ' full' : '')}>
        {choices.map(h => <button key={h.id} aria-pressed={general === h} aria-label={h.name} onClick={() => pick(h)}>
          <img alt="" src={portrait(h.id, profile.prefs.skins, h.portraitKey)}/>
          <span>{h.name}</span><i>{factions[h.factionId ?? ''] || '将'}</i>
        </button>)}
        {!choices.length && <p>没有匹配的武将。</p>}
      </div>
      <div className="sh-general">
        <div className="sh-portrait"><img src={portrait(general.id, profile.prefs.skins, general.portraitKey)} alt=""/></div>
        <div><div className="row"><h2>{general.name}</h2><span><Shield size={15}/>基础体力 {general.baseHp}</span></div>
          <div className="sh-skills">{general.skills.map(s => <p key={s.id || s.name}><b>{s.name}</b>{s.description}</p>)}</div>
        </div>
      </div>
      <footer className="bar"><small>{free ? '自选模式 · 可指定任意可出征武将' : '五名候选 · 同一人物仅占一席'}</small>
        <button className="primary" disabled={busy || !available} onClick={() => {
          if (view.hasSave) setConfirm(true)
          else start(general.id, rank)
        }}><Swords size={20}/>确认出征</button></footer>
    </div>
    {rules && <Modal title={clean(edition.name)} close={() => setRules(false)}><p>{edition.description}</p></Modal>}
    {confirm && <Modal title="替换上次征程" close={() => setConfirm(false)}>
      <p>将以{general.name}开始新征程。上次征程会被替换，山河册和历次战绩会保留。</p>
      <p className="sh-notes">如需保留原存档，可先在存档管理中导出。</p>
      <button className="primary wide" disabled={busy} onClick={() => { setConfirm(false); start(general.id, rank) }}>替换并出征</button>
    </Modal>}
  </section>
}
