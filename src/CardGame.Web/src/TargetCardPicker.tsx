import type { CSSProperties, ReactNode } from 'react'
import { X } from 'lucide-react'
import { CardFace, cardLabel } from './BattleCards'
import { targetPickKey } from './game/targetCards'
import type { Decision } from './game/useDecision'
import './target-card-picker.css'

export function TargetCardPicker({d,picker,clock}: {
  d: Decision; picker: NonNullable<Decision['zonePicker']>; clock?: ReactNode
}) {
  const play = d.prompt?.kind === 'PlayCard'
  const plan = d.arrangement.active
  const take = plan?.kind === 'take' && plan.index === 0 ? plan : null
  const longest = Math.max(...picker.zones.map(z => z.cards.length))
  return <section className="decision target-card-picker" aria-label={picker.title} data-prompt={d.prompt?.kind}
    style={{'--zone-count':picker.zones.length,'--zone-columns':Math.max(3,Math.min(8,longest))} as CSSProperties}>
    <header role="status"><strong>{picker.title}</strong><span>{picker.hint}</span>
      {take && <small>{take.selected.length} / 2</small>}</header>
    {play && <button className="target-close" aria-label="取消" disabled={d.disabled} onClick={d.clear}><X/></button>}
    <div className="action-options">
      {picker.zones.map(zone => <div key={zone.name} className="target-zone" role="group" aria-label={zone.name}>
        <b>{zone.name}</b>
        <div className="target-cards">{zone.cards.map((pick,i) => {
          const {action,slot,title,card} = pick
          if (action.deferTargetHand && action.targetCardId == null) return <button key={action.id}
            className="inspect-hand" disabled={d.disabled} onClick={() => d.submitAction(action.id)}>查看手牌</button>
          const name = card ? cardLabel(card) : '暗手牌位 ' + ((slot ?? i) + 1)
          const key = targetPickKey(pick)
          const selected = take?.selected.includes(key)
          return <button key={action.id + '/' + slot} aria-pressed={selected}
            disabled={d.disabled || !!take && !selected && take.selected.length === 2} data-hand-slot={slot}
            title={title ?? name} aria-label={card ? name : picker.title + ' · ' + name}
            onClick={() => {
              if (take) return d.arrangement.edit({...take,selected:selected
                ? take.selected.filter(k => k !== key) : [...take.selected,key]})
              if (play && slot != null) d.chooseHandSlot(action.id,slot)
              else d.submitAction(action.id)
            }}>
            <CardFace card={card}/>
          </button>
        })}</div>
      </div>)}
    </div>
    {take && <div className="actions">
      <button className="primary" disabled={!d.canConfirm} onClick={d.confirm}>确定</button>
      <button className="secondary" disabled={d.disabled || !take.selected.length} onClick={d.clear}>重置</button>
    </div>}
    {picker.finish && <div className="actions"><button className="secondary" disabled={d.disabled}
      onClick={() => d.submitAction(picker.finish!.id)}>结束额外弃置</button></div>}
    {clock}
  </section>
}
