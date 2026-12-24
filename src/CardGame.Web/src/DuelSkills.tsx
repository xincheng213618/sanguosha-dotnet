import { useEffect, useLayoutEffect, useRef, useState, type ReactElement } from 'react'
import { ChevronDown, ChevronUp, Lock, Sword } from 'lucide-react'
import { TacticIcon } from './BattleMarket'
import sword from './effects/duel-opening.webp'
import dragon from './wushuang/dragon.webp'
import type { GameSnapshot, GeneralSkill, PlayerSnapshot, RoomView } from './game/protocol'
import './duel-skills.css'

// Keep this state across the shop → table transition. Reconnecting directly
// to a live table or closing a shop preview must not start another intro.
// Only the mixed case (an AI move already arrived with the first deal) needs
// room before the cut-in. An ordinary deal is interactive immediately.
export const openingLead = 0.38

export function useDuelOpening(game:GameSnapshot, enabled:boolean) {
  const [armed, arm] = useState(false)
  const shop = game.wushuang
  const preparing = game.turnNumber === 0 && (shop?.phase === 'OpeningTactic' || !!shop?.waitingForShop)
  const finished = !shop || game.turnNumber > 1 || game.status === 'Completed'
  useEffect(() => {
    if (!enabled || finished) arm(false)
    else if (preparing && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      for (const src of [sword, dragon]) {
        const preload = new Image()
        preload.src = src
        void preload.decode().catch(() => {})
      }
      arm(true)
    }
  },[preparing,enabled,finished])
  if (!enabled || !armed || finished || game.turnNumber !== 1 || shop?.phase === 'OpeningTactic')
    return null
  // When the AI needs no responses, the first packet can already be a
  // purchase window. Keep that window immediately operable.
  return <div className="duel-opening" aria-hidden="true" data-market={shop?.phase === 'Shopping' || undefined}>
    <img className="duel-gold" src={dragon} alt="" draggable={false}/>
    <img className="duel-emblem" src={sword} alt="" draggable={false} onAnimationEnd={() => arm(false)} onError={() => arm(false)}/>
  </div>
}

// Both players share the catalog, but only the seat snapshot identifies
// which tactics it actually owns. Purchases and the log are not a source.
export function duelTactics(player: PlayerSnapshot, catalog: RoomView['wushuangTactics']) {
  return (player.wushuangTacticIds ?? []).map(id => {
    const tactic = catalog?.find(t => t.id === id)
    const quality = tactic?.quality ?? 1
    return {id, name:tactic?.name ?? '战法 ' + id, description:tactic?.description ?? '',
      skillId:'wushuang:tactic-' + id, quality, icon:<TacticIcon id={id} quality={quality}/>}
  })
}

export function TacticName({name}: {name:string}) {
  const length = name.replace(/\s*[IVX]+$/, 'Ⅰ').length
  return <span className="tactic-name" data-length={Math.min(7,length)}>{name}</span>
}

// The two seats have different space available. Page in whole rows and
// reserve half a cell for the arrows only when there is another page.
export function DuelTactics({badges, mine, follow = -1, prompt}: {
  badges: ReactElement[]; mine?: boolean; follow?: number; prompt?: number
}) {
  const space = useRef<HTMLDivElement>(null)
  const [size, fit] = useState(mine ? 12 : 10)
  const [page, show] = useState(0)
  const last = Math.ceil(badges.length / size) - 1
  const start = Math.min(page,last) * size
  useLayoutEffect(() => {
    const area = space.current!
    const update = () => {
      const {width,height} = area.getBoundingClientRect()
      const cell = area.querySelector('[data-tactic]')?.getBoundingClientRect().width
      if (!cell) return
      const rows = Math.max(1, Math.floor((height + .5) / cell))
      const cols = (width + .5) / cell
      const arrows = Math.floor(cols) * rows < badges.length
      fit(Math.max(1, Math.floor(cols - (arrows ? .5 : 0))) * rows)
    }
    update()
    const observer = new ResizeObserver(update)
    observer.observe(area)
    return () => observer.disconnect()
  }, [badges.length])
  useLayoutEffect(() => {
    if (follow >= 0) show(Math.floor(follow / size))
    else show(current => Math.min(last,current))
  }, [follow,prompt,last,size])
  return <div className={'duel-grid ' + (mine ? 'my-tactics' : 'duel-skill-tactics')}
    role="group" aria-label={mine ? '我的战法' : '对手战法'} ref={space}>
    {last > 0 && <div className="duel-pages">
      <button type="button" aria-label="上一组战法" title="上一组战法" disabled={!start}
        onClick={() => show(page - 1)}><ChevronUp/></button>
      <button type="button" aria-label="下一组战法" title="下一组战法" disabled={page >= last}
        onClick={() => show(page + 1)}><ChevronDown/></button>
    </div>}
    <div className="duel-marks">{badges.slice(start,start + size)}</div>
  </div>
}

export function DuelSkills({player, tactics, inspect}: {
  player: PlayerSnapshot; tactics: RoomView['wushuangTactics']; inspect: () => void
}) {
  if (!player.isGeneralPublic || player.identityConcealed) return null
  const extra = new Set(player.wushuangExtraSkillIds)
  const originals: GeneralSkill[] = []
  const acquired: GeneralSkill[] = []
  for (const skill of player.skills ?? []) {
    const id = skill.id ?? skill.contentId
    if (id?.startsWith('wushuang:tactic-')) continue
    if (id && extra.has(id)) acquired.push(skill)
    else originals.push(skill)
  }
  const free = player.wushuangFreeSkillSlots ?? 0
  const owned = duelTactics(player,tactics)
  if (!originals.length && !acquired.length && !free && !owned.length) return null

  function skillButton(skill: GeneralSkill) {
    const locked = skill.tags?.includes('Locked')
    const Mark = locked ? Lock : Sword
    const label = (locked ? '锁定技 ' : '技能 ') + skill.name
    return <button type="button" key={skill.id ?? skill.contentId ?? skill.name} className="duel-skill"
      aria-label={'查看' + label} title={label + '\n' + skill.description} onClick={inspect}>
      <Mark aria-hidden="true"/><span>{skill.name}</span>
    </button>
  }
  return <section className="duel-skills" aria-label="对手技能和战法">
    <div className="duel-skill-rows">
      {!!originals.length && <div className="duel-skill-row">{originals.map(skillButton)}</div>}
      {(free > 0 || !!acquired.length) && <div className="duel-skill-row" role="group" aria-label="额外技能">
        {Array.from({length:free}, (_, i) => <span key={i} className="duel-skill" title="空余技能槽">空</span>)}
        {acquired.map(skillButton)}
      </div>}
    </div>
    {!!owned.length && <DuelTactics badges={owned.map(({id,name,description,quality,icon}) =>
      <button type="button" key={id} onClick={inspect} data-tactic={id}
        data-quality={quality} aria-label={'查看战法 ' + name} aria-description={description || undefined}
        title={description ? name + '　' + description : name}>
        {icon}<TacticName name={name}/>
      </button>)}/>}
  </section>
}
