import { useEffect, useRef, type CSSProperties } from 'react'
import { ArrowDownAZ } from 'lucide-react'
import { cardIndex } from './art'
import { DuelTactics } from './DuelSkills'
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
  if (!self.shanheTactics?.length && !piles.length) return null
  return <div className="role-piles">
    {!!self.shanheTactics?.length && <button className="my-tactics" aria-label={'查看战法 ' + self.shanheTactics.length + ' 项'}
      title={self.shanheTactics.map(t => t.name).join('、')} onClick={inspect}>
      {self.shanheTactics.slice(0,2).map((t,i) => <TacticMark key={t.id + i} tactic={t}/>)}
      <small>战法 {self.shanheTactics.length}</small>
    </button>}
    {piles.length > 0 && <button onClick={inspect}>{piles.map(p => p.name + ' ' + p.count).join(' · ')}</button>}
  </div>
}

export function SkillRail({self,d,inspect,view}: DockProps & {view?:RoomView}) {
  const {primary,secondary} = generals(self,self.seat)
  const tactics = view?.game?.wushuang ? self.wushuangTacticIds ?? [] : []
  const skills = [...(primary?.skills ?? []), ...(secondary?.skills ?? [])]
    .filter(s => s.name !== '无' && !tactics.some(id => s.id === 'wushuang:tactic-' + id))
  // A prompt belongs to this seat and revision. Highlighting it must never
  // select a command or carry a payment into a subsequent decision.
  const selectedId = d?.selectedSkillId ?? d?.prompt?.skillPrompt?.skillId
  const activeButton = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    const el = activeButton.current
    if (el && el.parentElement && el.parentElement.scrollHeight > el.parentElement.clientHeight)
      el.scrollIntoView({block:'nearest',inline:'nearest'})
  }, [selectedId,skills.length])
  return <>
    <DuelTactics ids={tactics} tactics={view?.wushuangTactics} inspect={inspect} d={d}/>
    {!!skills.length && <div className={'skill-rail' + (skills.length > 2 ? ' paired' : '')} aria-label="我的技能">
      {skills.map((s,i) => {
        const state = view?.skillProgress?.find(item => item.contentId === s.id)
        const value = state?.progressText || state?.stateText
        const usable = !!s.id && !!d?.railSkills.has(s.id) && !d.disabled
        const selected = !!selectedId && (s.id === selectedId || s.contentId === selectedId)
        const frame = skillFrame(s)
        return <button key={i} ref={selected ? activeButton : undefined} className={'skill-button' + (usable ? ' usable' : '')} data-skill={s.id}
          style={{backgroundImage:'url(/art/Table/selfseat__skill' + frame + (usable || selected ? '_up' : '_disabled') + '.png)'}}
          aria-label={s.name} aria-pressed={selected || usable ? selected : undefined}
          onClick={() => { if (usable) d!.selectSkill(s.id!); else inspect() }}>
          <span className={s.name.length > 2 ? 'long-skill' : undefined}>{s.name}</span>
          {value && <small>{value}</small>}
        </button>
      })}
    </div>}
  </>
}
