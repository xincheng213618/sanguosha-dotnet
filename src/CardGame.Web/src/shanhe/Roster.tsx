import { useLayoutEffect, useMemo, useRef, useState } from 'react'
import { Ban, Check, ChevronLeft, ChevronRight, Pencil, Search } from 'lucide-react'
import { factions, numerals, portrait } from '../art'
import { Modal } from '../Controls'
import type { GeneralChoice } from '../game/protocol'
import { useJourney } from './api'
import './Roster.css'

const key = 'card.shanhe.roster'
const minimum = 5
const pageSize = 36
type Plan = { name: string; banned: Set<string> }

function characters(generals: GeneralChoice[], banned: Set<string>) {
  return new Set(generals.filter(g => !banned.has(g.id)).map(g => g.characterId ?? g.id)).size
}

// Device preference only. A content update may retire a general, or merge two
// editions into one character. Never leave a stored list unable to deal five.
function readPlans(generals: GeneralChoice[]) {
  const plans: Plan[] = Array.from({ length: 5 }, (_, i) =>
    ({ name: i ? '方案' + numerals[i] : '山河图', banned: new Set() }))
  let active = 0
  try {
    const data = JSON.parse(localStorage.getItem(key) ?? 'null')
    if (Array.isArray(data?.plans)) {
      const ids = new Set(generals.map(g => g.id))
      plans.forEach((plan, i) => {
        const item = data.plans[i]
        if (typeof item?.name === 'string' && item.name.trim()) plan.name = item.name.trim().slice(0, 8)
        if (!Array.isArray(item?.banned)) return
        const banned = new Set<string>(item.banned.filter((id: unknown) => typeof id === 'string' && ids.has(id)))
        if (banned.size && characters(generals, banned) >= minimum) plan.banned = banned
      })
      if (Number.isInteger(data.active) && plans[data.active]) active = data.active
    }
  } catch { /* Browsers with storage disabled can still use the full pool. */ }
  return { plans, active }
}

export function eligibleRoster(generals: GeneralChoice[]) {
  const { plans, active } = readPlans(generals)
  return generals.filter(g => !plans[active].banned.has(g.id))
}

export function RosterFace({ hero }: { hero: GeneralChoice }) {
  const { profile } = useJourney()
  const src = portrait(hero.id, profile.prefs.skins, hero.portraitKey)
  if (!src.startsWith('/art/lobby-')) return <img src={src} alt=""/>
  const faction = hero.factionId === 'god' ? 'shen' : hero.factionId
  if (!faction || !['wei', 'wu', 'shu', 'qun', 'jin', 'shen'].includes(faction)) return <strong>{hero.name[0]}</strong>
  return <img className="pool-insignia" alt="" src={'/art/gallery-faction-' + faction + '.png'}/>
}

function Editions({ list, value, select }: {
  list: string[]; value: string; select: (edition: string) => void
}) {
  const strip = useRef<HTMLDivElement>(null)
  const move = (direction: number) => {
    const row = strip.current!
    row.scrollBy({ left: direction * row.clientWidth * .8 })
  }
  return <div className="pool-editions">
    <button aria-label="上一组版本" onClick={() => move(-1)}><ChevronLeft/></button>
    <div ref={strip} role="group" aria-label="武将版本">
      {['', ...list].map(e => <button key={e} aria-pressed={e === value}
        onClick={event => {
          event.currentTarget.scrollIntoView({ block: 'nearest', inline: 'nearest' })
          select(e)
        }}>{e || '全部'}</button>)}
    </div>
    <button aria-label="下一组版本" onClick={() => move(1)}><ChevronRight/></button>
  </div>
}

export function Roster({ close, applied }: { close: () => void; applied: () => void }) {
  const { setup: { generals } } = useJourney()
  const [{ plans, active }, update] = useState(() => readPlans(generals))
  const [index, choose] = useState(active)
  const [rename, edit] = useState<string>()
  const [edition, tab] = useState('')
  const [faction, side] = useState('')
  const [query, search] = useState('')
  const [onlyBanned, limit] = useState(false)
  const [page, turn] = useState(0)
  const [error, warn] = useState('')
  const list = useRef<HTMLDivElement>(null)
  const plan = plans[index]
  const duplicate = rename != null && plans.some((p, i) => i !== index && p.name === rename.trim())
  const count = characters(generals, plan.banned)
  const entries = useMemo(() => generals.map(g => ({
    g, category: g.rosterCategory || '其他',
    text: [g.name, g.id, g.variant, g.rosterCategory, ...g.skills.map(s => s.name)].join(' ').toLowerCase(),
  })), [generals])
  const editions = [...new Set(entries.map(e => e.category))]
  const term = query.trim().toLowerCase()
  const matches = entries.filter(({ g, category, text }) => (!edition || edition === category) &&
    (!faction || g.factionId === faction) && (!term || text.includes(term)) && (!onlyBanned || plan.banned.has(g.id)))
  const pages = Math.max(1, Math.ceil(matches.length / pageSize))
  const current = Math.min(pages - 1, page)
  const shown = matches.slice(current * pageSize, (current + 1) * pageSize)
  const clear = () => { turn(0); warn('') }
  useLayoutEffect(() => { list.current!.scrollTop = 0 }, [index, edition, faction, query, onlyBanned, current])

  function change(patch: Partial<Plan>) {
    if (patch.banned && characters(generals, patch.banned) < minimum) {
      warn('至少保留 5 名不同角色，同一角色的多个版本只计 1 名。')
      return
    }
    update({ plans: plans.map((p, i) => i === index ? { ...p, ...patch } : p), active })
    warn('')
  }
  function save() {
    try {
      localStorage.setItem(key, JSON.stringify({
        active: index, plans: plans.map(p => ({ name: p.name, banned: [...p.banned] })),
      }))
    } catch {
      warn('无法在此浏览器保存将池，方案尚未应用。')
      return
    }
    applied()
    close()
  }

  return <Modal title="将池" close={close} size="sh-roster">
    <div className="pool-layout">
      <aside>
        <header>禁将方案<button title="重命名所选方案" aria-label="重命名方案"
          onClick={() => edit(plan.name)}><Pencil/></button></header>
        {plans.map((p, i) => <button className="pool-plan" key={i} aria-label={p.name}
          aria-current={active === i} aria-pressed={index === i} title={p.name + (active === i ? ' · 使用中' : '')}
          onClick={() => { choose(i); clear() }}>
          <i>{numerals[i]}</i><b>{p.name}</b>{active === i && <Check aria-label="使用中"/>}
        </button>)}
        <p>禁将仅影响随机五将。自选时仍可使用全部武将。<br/>方案保存在本机浏览器。</p>
      </aside>
      <section className="pool-selection">
        <Editions list={editions} value={edition} select={e => { tab(e); clear() }}/>
        <div className="pool-gallery">
          <div className="pool-filters">
            <div role="group" aria-label="势力">
              {['', ...Object.keys(factions).filter(f => generals.some(g => g.factionId === f))].map(f =>
                <button key={f} data-side={f} aria-pressed={faction === f}
                  onClick={() => { side(f); clear() }}>{factions[f] || '全部势力'}</button>)}
            </div>
            <label><Search/><input aria-label="搜索武将或技能" type="search" placeholder="武将、技能或编号"
              value={query} onChange={e => { search(e.target.value); clear() }}/></label>
            <button aria-pressed={onlyBanned} onClick={() => { limit(!onlyBanned); clear() }}>仅看已禁</button>
          </div>
          <div className="pool-grid" ref={list} role="group" aria-label="武将列表">
            {shown.map(({ g, category }) => {
              const off = plan.banned.has(g.id)
              const names = g.skills.map(s => s.name).join(' ')
              return <button key={g.id} aria-pressed={off} data-general={g.id} data-side={g.factionId}
                title={[g.name, category, g.variant, names, off ? '点击启用' : '点击禁用'].filter(Boolean).join(' · ')}
                aria-label={(off ? '启用 ' : '禁用 ') + g.name + ' · ' + category}
                onClick={() => {
                  const banned = new Set(plan.banned)
                  if (off) banned.delete(g.id)
                  else banned.add(g.id)
                  change({ banned })
                }}>
                <span>
                  <RosterFace hero={g}/>
                  <i>{factions[g.factionId ?? '']}</i>
                  {off && <Ban/>}
                  <b className={g.name.length > 5 ? 'dense' : ''}>{g.name}</b>
                </span>
                <small>{off ? '已禁用' : names || category}</small>
              </button>
            })}
            {!shown.length && <p>{onlyBanned && !plan.banned.size ? '此方案没有禁用武将' : '没有符合条件的武将'}</p>}
          </div>
          <div className="pool-actions">
            <button onClick={() => change({ banned: new Set() })} disabled={!plan.banned.size}>全部启用</button>
            {onlyBanned ? <button disabled={!matches.length} onClick={() => {
              const banned = new Set(plan.banned)
              matches.forEach(m => banned.delete(m.g.id))
              change({ banned })
            }}>启用筛选结果</button> : <>
              <button disabled={!matches.length} onClick={() =>
                change({ banned: new Set([...plan.banned, ...matches.map(m => m.g.id)]) })}>禁用筛选结果</button>
              <button disabled={!matches.length} onClick={() => {
                const kept = new Set(matches.map(m => m.g.id))
                change({ banned: new Set(generals.filter(g => !kept.has(g.id)).map(g => g.id)) })
              }}>仅用筛选结果</button>
            </>}
            <div>
              <span className="pool-results">共 {matches.length} 个版本</span>
              <button aria-label="上一页" disabled={!current} onClick={() => turn(current - 1)}><ChevronLeft/></button>
              <span>{current + 1} / {pages}</span>
              <button aria-label="下一页" disabled={current + 1 >= pages} onClick={() => turn(current + 1)}><ChevronRight/></button>
            </div>
          </div>
        </div>
        <div className="pool-summary">
          <button className="sh-red-button" title="保存所有修改，应用所选方案" onClick={save}>方案应用</button>
          {error && <p role="alert">{error}</p>}
          <span>已禁版本<b>{plan.banned.size} / {generals.length}</b></span>
          <span>可用角色<b>{count} / 至少 5</b></span>
        </div>
      </section>
    </div>
    {rename != null && <Modal size="sh-ledger" title="重命名方案" close={() => edit(undefined)}>
      <form onSubmit={e => {
        e.preventDefault()
            if (rename.trim() && !duplicate) { change({ name: rename.trim() }); edit(undefined) }
      }}>
        <input aria-label="方案名称" autoFocus maxLength={8} value={rename} onChange={e => edit(e.target.value)}/>
        {duplicate && <p role="alert">这个方案名已在使用。</p>}
        <div className="sh-actions">
          <button type="button" className="secondary" onClick={() => edit(undefined)}>取消</button>
          <button className="primary" disabled={!rename.trim() || duplicate}>确定</button>
        </div>
      </form>
    </Modal>}
  </Modal>
}
