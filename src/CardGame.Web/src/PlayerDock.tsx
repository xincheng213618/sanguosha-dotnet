import { useEffect, useRef, type CSSProperties } from 'react'
import { ArrowDownAZ } from 'lucide-react'
import { cardIndex } from './art'
import { TacticIcon } from './BattleMarket'
import { TacticMark } from './BattlePlayer'
import { cardLabel, EquipmentIcon } from './BattleCards'
import { generals } from './game/board'
import { cardPip, playerPiles } from './game/materials'
import type { GeneralSkill, PlayerSnapshot, RoomView } from './game/protocol'
import type { Decision } from './game/useDecision'
import type { HandOrder } from './game/useTableTools'
import type { CardText } from './transport'

type DockProps = {
  self: PlayerSnapshot
  d?: Decision
  inspect: () => void
}

const slotLabels: Record<string,string> = {
  Weapon:'武器', Armor:'防具', DefensiveHorse:'防御坐骑', OffensiveHorse:'进攻坐骑', Treasure:'宝物',
}

export function SortHand({order,d,catalog}: {order:HandOrder; d?:Decision; catalog:CardText[]}) {
  return <button className="sort-hand" aria-label="整理手牌" disabled={d?.aiming || d?.disabled}
    title="按类别、牌名、花色和点数整理。出牌时也可横拖手牌或用 Shift + 方向键调整。"
    onClick={() => order.sort(cardIndex.size ? cardIndex : new Map(catalog.map(c => [c.kind,c])))}>
    <ArrowDownAZ size={14}/><span>整理手牌</span>
  </button>
}

export function Gear({self,d,inspect}: DockProps) {
  // Expanded and abolished slots are seat state. Leave a usable equipment
  // card at its own slot during payment, even on a phone.
  const remaining = new Set(self.equipment)
  const slots = Object.entries(slotLabels).flatMap(([slot,name]) => {
    const cards = self.equipment.filter(card => card.occupiedEquipmentSlot === slot ||
      (!card.occupiedEquipmentSlot && cardIndex.get(card.kind)?.slot === name))
    cards.forEach(card => remaining.delete(card))
    const capacity = self.isEquipmentAreaAbolished ? 0 : self.equipmentSlotCapacities?.[slot] ?? 1
    return Array.from({length:Math.max(1,capacity,cards.length)}, (_,i) =>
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
        const payable = d?.availableCards.includes(card.id)
        const selected = d?.selectedCards.includes(card.id) || !!effect && d?.selectedAction?.id === effect.id
        const usable = !d?.disabled && (effect || payable)
        const label = cardLabel(card)
        const conversion = d?.viewAs.get(card.id)
        const asCard = conversion && cardIndex.get(conversion)?.displayName
        return <button key={card.id} title={label + (effect ? ' · ' + effect.label : '')}
          aria-label={label} aria-pressed={!!selected} data-equipment-id={card.id}
          className={'gear-slot' + (usable ? ' usable' : '')} onClick={() => {
            if (!d || d.disabled) return inspect()
            if (payable) return d.selectCard(card.id)
            if (!effect) return inspect()
            if (selected) d.clear()
            else d.submitAction(effect.id)
          }}>
          <EquipmentIcon card={card}/><span>{card.displayName}</span>
          {asCard && <b className="gear-conversion">{asCard}</b>}
          <small className={card.suit === 'Diamond' || card.suit === 'Heart' ? 'red' : ''}>{cardPip(card)}</small>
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
  if (view?.game?.wushuang) return (self.wushuangTacticIds ?? []).map(id => {
    const rule = view.wushuangTactics?.find(t => t.id === id)
    const quality = rule?.quality ?? 1
    return {id, name:rule?.name ?? '战法 ' + id, skillId:'wushuang:tactic-' + id, quality,
      icon:<TacticIcon id={id} quality={quality}/>}
  })
  return (self.shanheTactics ?? []).map(t => ({
    id:t.id, name:t.name, skillId:t.skillId, quality:t.rarity ?? 1, icon:<TacticMark tactic={t}/>,
  }))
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
  return <>
    {!!tactics.length && <div className="my-tactics" role="group" aria-label="我的战法">
      {tactics.map(({id,name,skillId,quality,icon},i) => {
        const usable = !!skillId && !!d?.railSkills.has(skillId) && !d.disabled
        const selected = !!skillId && selectedId === skillId
        return <button key={id + ':' + i} type="button" ref={selected ? activeButton : undefined}
          data-quality={quality} data-tactic={id} aria-label={(usable ? '发动战法 ' : '查看战法 ') + name}
          aria-pressed={usable || selected ? selected : undefined} title={name}
          onClick={() => { if (usable) d!.selectSkill(skillId); else inspect() }}>
          {icon}<span className="tactic-name" data-length={Math.min(7, name.replace(/\s*[IVX]+$/, 'Ⅰ').length)}>{name}</span>
        </button>
      })}
    </div>}
    {!!skills.length && <div className={'skill-rail' + (skills.length > 3 ? ' paired' : '')} aria-label="我的技能">
      {skills.map((s,i) => {
        const usable = !!s.id && !!d?.railSkills.has(s.id) && !d.disabled
        const selected = !!selectedId && (s.id === selectedId || s.contentId === selectedId)
        const frame = skillFrame(s)
        return <button key={i} ref={selected ? activeButton : undefined} className={'skill-button' + (usable ? ' usable' : '')} data-skill={s.id}
          style={{backgroundImage:'url(/art/Table/selfseat__skill' + frame + (usable || selected ? '_up' : '_disabled') + '.png)'}}
          aria-label={s.name} aria-pressed={selected || usable ? selected : undefined}
          onClick={() => { if (usable) d!.selectSkill(s.id!); else inspect() }}>
          <span className={s.name.length > 2 ? 'long-skill' : undefined}>{s.name}</span>
        </button>
      })}
    </div>}
  </>
}
