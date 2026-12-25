import type { CSSProperties } from 'react'
import { ChessKnight, Gem, ShieldHalf, Sword } from 'lucide-react'
import { cardIndex, equipmentArt } from './art'
import { cardLabel } from './BattleCards'
import { suits } from './game/materials'
import type { CardSnapshot } from './game/protocol'
import './gear.css'

export const equipmentSlots: readonly [string,string][] = [
  ['Weapon', '武器'], ['Armor', '防具'], ['DefensiveHorse', '防御坐骑'],
  ['OffensiveHorse', '进攻坐骑'], ['Treasure', '宝物'],
]

// A moved or converted card uses the slot assigned by the server. The printed
// slot is a fallback for older snapshots with no placement information.
export function equipmentSlot(card:CardSnapshot) {
  if (card.occupiedEquipmentSlot) return card.occupiedEquipmentSlot
  const printed = cardIndex.get(card.kind)?.slot
  return equipmentSlots.find(([,label]) => label === printed)?.[0]
}

export function equipmentOrder(card:CardSnapshot) {
  const slot = equipmentSlot(card)
  const index = equipmentSlots.findIndex(([id]) => slot === id)
  return index < 0 ? equipmentSlots.length : index
}

export function EquipmentStrip({card, compact}: {card:CardSnapshot; compact?:boolean}) {
  const slot = equipmentSlot(card)
  const mount = slot === 'DefensiveHorse' || slot === 'OffensiveHorse'
  const marker = mount ? slot === 'DefensiveHorse' ? '+1' : '-1' :
    slot === 'Weapon' ? cardIndex.get(card.kind)?.range : undefined
  const Icon = mount ? ChessKnight : slot === 'Weapon' ? Sword : slot === 'Armor' ? ShieldHalf : Gem
  const art = !compact && equipmentArt(card.kind)
  return <span className={'equipment-strip' + (compact ? ' equipped-row' : '')}
      title={compact ? cardLabel(card) : undefined} data-fx-card-id={card.id} data-slot={slot}
      style={{'--name-length':Math.max(1,card.displayName.length)} as CSSProperties}>
    {art ? <span className="equipment-art"><img src={art} alt=""/></span> :
      <Icon aria-hidden="true" strokeWidth={2.6}/>}
    {marker != null && <span className="equipment-marker">{marker}</span>}
    <span className="equipment-name">{card.displayName}</span>
    <small className={card.suit === 'Heart' || card.suit === 'Diamond' ? 'red' : ''}>
      {card.rankText}{suits[card.suit]}
    </small>
  </span>
}
