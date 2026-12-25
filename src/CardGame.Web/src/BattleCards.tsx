import { Heart, Shield } from 'lucide-react'
import { cardPip } from './game/materials'
import { judgmentMark } from './game/playerNotes'
import type { CardSnapshot, PlayerSnapshot } from './game/protocol'

export function cardLabel(card: CardSnapshot) {
  return [card.qinJudgmentSlot && judgmentMark(card).label, card.displayName, cardPip(card),
    card.identitySkillName, card.skillMarkLabel].filter(Boolean).join(' ')
}

export { CardFace } from './CardFace'

export function Health({ p }: {p: PlayerSnapshot}) {
  const dual = p.happyQiaoHealth
  const label = dual ? '大乔体力 ' + dual.daQiaoHp + '，小乔体力 ' + dual.xiaoQiaoHp + '，上限 ' + dual.maximumHp :
    p.hpUndefined ? '体力未定' : '体力 ' + p.hp + '/' + p.maxHp
  return <span className={'health' + (p.hp <= 1 ? ' critical' : p.hp === 2 ? ' wounded' : '')}
    role="img" aria-label={label} title={label}>
    {dual ? <><Heart fill="currentColor"/>{dual.daQiaoHp}·{dual.xiaoQiaoHp}</> :
      p.hpUndefined ? '—' : p.maxHp > 5 || p.hp < 1 || !!p.armor ? <><i className="lit"/><span className="hp-value">{p.hp}/{p.maxHp}</span></> :
        Array.from({ length: p.maxHp }, (_, i) => <i key={i} className={i < p.hp ? 'lit' : ''}/>)}
    {!!p.armor && <span className="armor" aria-label={'护甲 ' + p.armor}><Shield size={13}/>{p.armor}</span>}
  </span>
}
