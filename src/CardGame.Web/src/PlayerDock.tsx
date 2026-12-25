import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type ReactElement } from 'react'
import { ArrowDownAZ } from 'lucide-react'
import { cardIndex } from './art'
import { DuelTactics, duelTactics, TacticName } from './DuelSkills'
import { TacticMark } from './BattlePlayer'
import { cardLabel } from './BattleCards'
import { equipmentSlot, equipmentSlots, EquipmentStrip } from './EquipmentStrip'
import { generals } from './game/board'
import { playerPiles } from './game/materials'
import type { GeneralSkill, PlayerSnapshot, RoomView } from './game/protocol'
import type { Decision } from './game/useDecision'
import type { HandOrder } from './game/useTableTools'
import type { CardText } from './transport'
import { rewardText } from './shanhe/rewardText'

type DockProps = {
  self: PlayerSnapshot
  d?: Decision
  inspect: () => void
}

export function SortHand({order,d,catalog}: {order:HandOrder; d?:Decision; catalog:CardText[]}) {
  return <button className="sort-hand" aria-label="整理手牌" disabled={d?.aiming || d?.disabled}
    title="按类别、牌名、花色和点数整理。出牌时也可横拖手牌或用 Shift + 方向键调整。"
    onClick={() => order.sort(cardIndex.size ? cardIndex : new Map(catalog.map(c => [c.kind,c])))}>
    <ArrowDownAZ size={14}/><span>整理手牌</span>
  </button>
}

export function Gear({self,d,inspect,hideEmptyMounts,duel}: DockProps & {hideEmptyMounts?:boolean; duel?:boolean}) {
  // Expanded and abolished slots are seat state. Leave a usable equipment
  // card at its own slot during payment, even on a phone.
  const remaining = new Set(self.equipment)
  const slots = equipmentSlots.flatMap(([slot,name]) => {
    const cards = self.equipment.filter(card => equipmentSlot(card) === slot)
    cards.forEach(card => remaining.delete(card))
    const capacity = self.isEquipmentAreaAbolished ? 0 : self.equipmentSlotCapacities?.[slot] ?? 1
    // Shanhe reserves the treasure slot and folds empty mounts. Other tables
    // show four base slots until a treasure is worn, expanded or abolished.
    if ((duel || !hideEmptyMounts) && slot === 'Treasure' && capacity === 1 && !cards.length) return []
    const mount = slot === 'DefensiveHorse' || slot === 'OffensiveHorse'
    const length = hideEmptyMounts && mount && capacity > 0 ? cards.length : Math.max(1,capacity,cards.length)
    return Array.from({length}, (_,i) =>
      ({card:cards[i],name,disabled:capacity === 0}))
  })
  for (const card of remaining) slots.push({card,name:'装备',disabled:false})
  return <div className="equipment-area">
    <div className="gear" aria-label="我的装备" style={{'--gear-count':slots.length} as CSSProperties}>
      {slots.map(({card,name,disabled},i) => {
        if (!card) return <span className={'gear-slot' + (disabled ? ' abolished' : '')} key={'empty' + i}
          title={name + (disabled ? '栏已废除' : '')}>{name}</span>
        const effects = d?.actions.filter(a => a.kind === 'UseEquipmentEffect' && a.equipmentKind === card.kind)
        const effect = effects?.length === 1 ? effects[0] : undefined
        const spear = d?.spear?.cardId === card.id ? d.spear : undefined
        const payable = d?.availableCards.includes(card.id)
        const selected = spear?.selected || d?.selectedCards.includes(card.id) || !!effect && d?.selectedAction?.id === effect.id
        const usable = !d?.disabled && (effect || payable || spear)
        const label = cardLabel(card)
        const conversion = d?.viewAs.get(card.id)
        const asCard = conversion && cardIndex.get(conversion)?.displayName
        return <button key={card.id} title={label + (effect ? ' · ' + effect.label :
          spear && !payable ? ' · 选择两张手牌当【杀】打出' : '')}
          aria-label={label} aria-pressed={!!selected} data-equipment-id={card.id}
          className={'gear-slot' + (usable ? ' usable' : '')} onClick={() => {
            if (!d || d.disabled) return inspect()
            if (payable) return d.selectCard(card.id)
            if (spear) return d.toggleSpear()
            if (!effect) return inspect()
            if (selected) d.clear()
            else d.submitAction(effect.id)
          }}>
          <EquipmentStrip card={card}/>
          {asCard && <b className="gear-conversion">{asCard}</b>}
        </button>
      })}
    </div>
  </div>
}

function skillFrame(skill: GeneralSkill) {
  const tags = skill.tags ?? ''
  if (tags.includes('Awakening')) return 'JueXing'
  if (tags.includes('Limited')) return 'XianDing'
  if (tags.includes('Locked')) return 'SuoDing'
  return 'PuTong'
}

export function RolePiles({self,inspect}: DockProps) {
  const piles = playerPiles(self,self.seat)
  if (!piles.length) return null
  return <div className="role-piles">
    <button onClick={inspect}>{piles.map(p => p.name + ' ' + p.count).join(' · ')}</button>
  </div>
}

// Each acquisition has its own mark. A pair of identical rewards can stack,
// and a passive or economic bonus need not have a corresponding skill.
function ownedTactics(self: PlayerSnapshot, view?: RoomView) {
  if (view?.game?.wushuang) return duelTactics(self,view.wushuangTactics)
  return (self.shanheTactics ?? []).map(t => ({
    id:t.id, name:t.name, skillId:t.skillId, quality:t.rarity ?? 1, icon:<TacticMark tactic={t}/>,
    description:rewardText(t.description),
  }))
}

// One row only. The two page arrows together use one badge of horizontal space.
function ShanheTactics({ badges, follow, prompt }: { badges:ReactElement[]; follow:number; prompt?:number }) {
  const space = useRef<HTMLDivElement>(null)
  const [cells, fit] = useState(11)
  const [expanded, expand] = useState(false)
  const [offset, show] = useState(0)
  const foldable = badges.length > 11
  const collapsed = foldable && !expanded
  const pages = !collapsed && badges.length > Math.min(11,cells)
  const size = Math.max(1, Math.min(collapsed ? 3 : 11, Math.floor(cells - (foldable ? .5 : 0) - (pages ? 1 : 0))))
  const last = Math.max(0,badges.length - size)
  const start = Math.min(offset,last)
  useLayoutEffect(() => {
    const area = space.current!
    const update = () => {
      const {width,height} = area.getBoundingClientRect()
      if (height > 0) fit(Math.floor(2 * width / height) / 2)
    }
    update()
    const observer = new ResizeObserver(update)
    observer.observe(area)
    return () => observer.disconnect()
  }, [])
  useLayoutEffect(() => {
    // A new decision may enable a conversion outside the current page. Reveal
    // it without selecting the skill, changing the player's hand or sending input.
    if (!foldable) expand(false)
    if (follow >= 0) show(Math.min(last, Math.floor(follow / size) * size))
    else if (!pages) show(0)
  }, [follow,prompt,last,size,foldable,pages])
  return <div className="shanhe-tactic-space" ref={space}>
    <div className="my-tactics shanhe-tactics" role="group" aria-label="我的战法"
      data-wide={Math.min(size,badges.length) > 3 || pages || undefined}
      onWheel={e => {
        if (!pages || e.ctrlKey) return
        show(Math.min(last,Math.max(0,start + Math.sign(e.deltaY || e.deltaX))))
      }}>
      {foldable && <button className="tactic-toggle" aria-expanded={expanded} type="button"
        aria-label={expanded ? '收起战法' : '展开战法'} title={expanded ? '收起战法' : '展开战法（每屏最多11个）'}
        onClick={() => expand(!expanded)}/>}
      {pages && <button type="button" className="tactic-previous" aria-label="上一组战法" title="上一组战法"
        disabled={!start} onClick={() => show(Math.floor((start - 1) / size) * size)}/>}
      {badges.slice(start,start + size)}
      {pages && <button type="button" className="tactic-next" aria-label="下一组战法" title="下一组战法"
        disabled={start >= last} onClick={() => show(Math.min(last,start + size))}/>}
    </div>
  </div>
}

export function SkillRail({self,d,inspect,view}: DockProps & {view?:RoomView}) {
  const {primary,secondary} = generals(self,self.seat)
  const tactics = ownedTactics(self,view)
  const tacticSkills = new Set(tactics.flatMap(t => t.skillId ? [t.skillId] : []))
  const skills = [...(primary?.skills ?? []), ...(secondary?.skills ?? [])]
    .filter(s => s.name !== '无' && !tacticSkills.has(s.id ?? s.contentId ?? ''))
  // A prompt belongs to this seat and revision. Highlighting it must never
  // select a command or carry a payment into a subsequent decision.
  const selectedId = d?.selectedSkillId ?? d?.prompt?.skillPrompt?.skillId
  const activeButton = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    const el = activeButton.current
    const rail = el?.parentElement
    if (el && rail && (rail.scrollHeight > rail.clientHeight || rail.scrollWidth > rail.clientWidth))
      el.scrollIntoView({block:'nearest',inline:'nearest'})
  }, [selectedId,skills.length,tactics.length])
  const duel = !!view?.game?.wushuang
  let follow = -1
  const badges = tactics.map((t,i) => {
    const {id,name,skillId,quality,icon} = t
    const usable = !!skillId && !!d?.railSkills.has(skillId) && !d.disabled
    const selected = !!skillId && selectedId === skillId
    if (selected || (usable && follow < 0)) follow = i
    const rule = t.description
    return <button key={id + ':' + i} type="button"
      data-quality={quality} data-tactic={id} aria-label={(usable ? '发动战法 ' : '查看战法 ') + name}
      aria-pressed={usable || selected ? selected : undefined} title={rule ? name + '　' + rule : name}
      aria-description={rule || undefined}
      onClick={() => { if (usable) d!.selectSkill(skillId); else inspect() }}>
      {icon}<TacticName name={name}/>
    </button>
  })
  return <>
    {!!tactics.length && (duel ? <DuelTactics mine badges={badges} follow={follow} prompt={d?.prompt?.promptId?.value}/>
      : <ShanheTactics badges={badges} follow={follow} prompt={d?.prompt?.promptId?.value}/>)}
    {!!skills.length && <div className={'skill-rail' + (skills.length > 3 ? ' paired' : '')} aria-label="我的技能">
      {skills.map((s,i) => {
        const usable = !!s.id && !!d?.railSkills.has(s.id) && !d.disabled
        const selected = !!selectedId && (s.id === selectedId || s.contentId === selectedId)
        const frame = skillFrame(s)
        return <button key={i} ref={selected ? activeButton : undefined} className={'skill-button' + (usable ? ' usable' : '')} data-skill={s.id}
          style={{backgroundImage:'url(/art/Table/selfseat__skill' + frame + (usable || selected ? '_up' : '_disabled') + '.png)'}}
          aria-label={s.name} aria-pressed={selected || usable ? selected : undefined}
          title={d?.showSkillHints ? s.description : undefined}
          onClick={() => { if (usable) d!.selectSkill(s.id!); else inspect() }}>
          <span className={s.name.length > 2 ? 'long-skill' : undefined}>{s.name}</span>
        </button>
      })}
    </div>}
  </>
}
