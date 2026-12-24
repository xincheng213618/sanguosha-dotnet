import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from 'react'
import { Check, Heart, Info, Layers3, Link2, Wine } from 'lucide-react'
import { cardArt, factions, portrait, roles, rolesInfo } from './art'
import { Modal } from './Controls'
import { AimGuide, targetAt, type Aim } from './AimGuide'
import type { BattleCue, CardSnapshot, PlayerSnapshot, RoomSeat } from './game/protocol'
import type { Decision } from './game/useDecision'
import { describe, type VisibleTable } from './game/visible'
import type { Preferences } from './preferences'
import { api, type CardText } from './transport'

const symbols = { Spade: '♠', Heart: '♥', Diamond: '♦', Club: '♣', None: '' }
export function cardLabel(card: CardSnapshot) {
  return card.displayName + ' ' + symbols[card.suit] + card.rankText
}

export function CardFace({ card, kind, label }: {card?: CardSnapshot; kind?: string; label?: string}) {
  const image = kind || card?.kind
  const red = card?.suit === 'Diamond' || card?.suit === 'Heart'
  return <span className="card-face">
    {image && <img className="card-picture" src={cardArt(image)} alt={label ?? card?.displayName ?? ''}/>}
    {card && card.suit !== 'None' && <span className="rank">
      <img src={'/art/Cards/rank-' + (red ? 'red_' : 'black_') + card.rankText + '.png'} alt=""/>
      <img src={'/art/Cards/suit-' + card.suit.toLowerCase() + '.png'} alt=""/>
    </span>}
  </span>
}

export function Health({ p }: {p: PlayerSnapshot}) {
  return <span className={'health' + (p.hp <= 1 ? ' critical' : p.hp === 2 ? ' wounded' : '')}
    role="img" aria-label={'体力 ' + p.hp + '/' + p.maxHp} title={'体力 ' + p.hp + '/' + p.maxHp}>
    {p.maxHp > 6 || p.hp < 1 ? <><Heart fill="currentColor"/>{p.hp}/{p.maxHp}</> :
      Array.from({ length: p.maxHp }, (_, i) => <i key={i} className={i < p.hp ? 'lit' : ''}/>)}
  </span>
}

function PlayerInfo({ p, name, prefs, close }: {p: PlayerSnapshot; name: string; prefs: Preferences; close: () => void}) {
  return <Modal title={p.seat + 1 + ' 号位 · ' + name} close={close}>
    <div className="info-head">
      {p.isGeneralPublic && <img src={portrait(p.generalId, prefs.skins)} alt=""/>}
      <section><h2>{p.generalName}</h2><Health p={p}/>
        <p>{p.role ? roles[p.role] : '身份未明'}　手牌 {p.handCount}</p>
      </section>
    </div>
    <div className="general-copy player-copy">
      {p.role && <p>{rolesInfo[p.role]}</p>}
      {p.skills?.map(s => <p key={s.id ?? s.name}><b>{s.name}</b>{s.description}</p>)}
      {p.activeEffects?.map((s,i) => <p key={i}><b>{s.skillName}</b>{s.description}</p>)}
      {(p.equipment.length + p.judgment.length > 0) && <>
        <h3>装备与判定</h3>
        <div className="info-cards">{[...p.equipment, ...p.judgment].map(c =>
          <span key={c.id} title={cardLabel(c)}><CardFace card={c}/></span>)}</div>
      </>}
    </div>
  </Modal>
}

type FighterProps = {
  player: PlayerSnapshot; name: string; prefs: Preferences; active: boolean; decision?: Decision
  inspect: () => void; self?: boolean
}

function Fighter({player: p, name, prefs, active, decision, inspect, self}: FighterProps) {
  const order = decision?.selectedTargets.indexOf(p.seat) ?? -1
  const target = !!decision?.availableTargets.includes(p.seat) && !decision.disabled
  const seen = p.isGeneralPublic
  const label = (p.seat + 1) + ' 号位 ' + (seen ? p.generalName : name)
  const state = [active && 'turn', target && 'available', order >= 0 && 'marked', !p.isAlive && 'fallen',
    self && 'self', p.isFaceDown && 'turned'].filter(Boolean).join(' ')
  return <article className={'fighter ' + state} data-fx-seat={p.seat} data-hp={p.hp}
    aria-label={label} data-active={active}>
    <button type="button" className="face" aria-label={target ? '选择目标 ' + label : '查看 ' + label}
      aria-pressed={target ? order >= 0 : undefined}
      onClick={() => target ? decision?.selectTarget(p.seat) : inspect()}>
      {seen ? <img data-fx-portrait alt="" src={portrait(p.generalId, prefs.skins)}/> :
        <span className="unknown">待选</span>}
      <span className={'identity-seal ' + (p.role ?? 'hidden-role')} title={p.role ? roles[p.role] : '尚未亮明身份'}>
        {p.role ? roles[p.role]?.[0] : (p.seat + 1)}
      </span>
      <span className="vertical-name">{seen ? p.generalName : name}</span>
      {order >= 0 && <span className="seal-target">{decision!.selectedTargets.length > 1 ? order + 1 : <Check/>}</span>}
      {!p.isAlive && <span className="fallen-seal">阵亡</span>}
      <span className="face-flags">
        {p.isChained && <Link2 aria-label="连环"/>}{p.hasAlcoholEffect && <Wine aria-label="酒"/>}
        {p.isFaceDown && <span>翻</span>}
        {p.judgment.map(c => <span key={c.id} title={cardLabel(c)}>{c.displayName[0]}</span>)}
        {p.markers?.map(m => <span key={m.kind} title={m.name}>{m.name[0]}{m.count > 1 && m.count}</span>)}
      </span>
      <span className="vitals"><Health p={p}/><span title="手牌数"><Layers3/>{p.handCount}</span></span>
    </button>
    <div className="player-caption"><span>{self ? '我' : (p.seat + 1) + '座'} · {name}</span>
      <button className="info-button" aria-label={'查看资料 ' + label} onClick={inspect}><Info/></button>
    </div>
    {!self && p.equipment.length > 0 && <button className="equipped" onClick={inspect} aria-label={label + '装备'}>
      {p.equipment.map(c => <img key={c.id} title={cardLabel(c)} alt={c.displayName} src={'/art/Cards/equip-' + c.kind + '.png'}/>)}
    </button>}
  </article>
}

function Hand({ cards, d }: { cards: CardSnapshot[]; d?: Decision }) {
  const [catalog, setCatalog] = useState<CardText[]>([])
  const [peek, setPeek] = useState<CardSnapshot>()
  const timer = useRef<number>(0)
  const hold = useRef(false)
  const drag = useRef<Aim | null>(null)
  const note = peek && catalog.find(info => info.kind === peek.kind)
  const visible = !d?.disabled && !d?.aiming && peek && note && cards.some(c => c.id === peek.id)
  useEffect(() => {
    let valid = true
    api.cards().then(info => { if (valid) setCatalog(info) }).catch(() => {})
    return () => { valid = false; clearTimeout(timer.current) }
  }, [])
  function hide() {
    clearTimeout(timer.current)
    setPeek(undefined)
  }
  useEffect(() => { if (d?.disabled || d?.aiming) hide() }, [d?.disabled,d?.aiming])
  function preview(c: CardSnapshot, element: HTMLButtonElement, touch = false) {
    if (d?.disabled || d?.aiming || peek?.id === c.id) return
    clearTimeout(timer.current)
    timer.current = window.setTimeout(() => {
      if (element.isConnected) { hold.current = touch; setPeek(c) }
    }, touch ? 430 : 520)
  }
  return <div className="hand-window" data-fx-hand>
    <div className="hand" style={{'--count': Math.max(cards.length, 1)} as CSSProperties}>
      {cards.map((c,i) => {
        const available = !d?.disabled && d?.availableCards.includes(c.id)
        const selected = d?.selectedCards.includes(c.id)
        return <button key={c.id} className={'hand-card' + (available ? ' playable' : '')}
          aria-pressed={!!selected} aria-disabled={!available} aria-label={cardLabel(c)} data-card-id={c.id}
          aria-describedby={visible && peek.id === c.id ? 'card-detail' : undefined}
          aria-keyshortcuts={i < 9 ? String(i + 1) : undefined}
          onPointerLeave={hide} onBlur={hide}
          onFocus={e => { if (e.currentTarget.matches(':focus-visible')) preview(c,e.currentTarget) }}
          onPointerDown={e => {
            hide()
            hold.current = false
            if (available && e.button === 0 && e.isPrimary) {
              drag.current = {id:e.pointerId, x:e.clientX, y:e.clientY}
              e.currentTarget.setPointerCapture(e.pointerId)
            }
            if (e.pointerType === 'touch') preview(c,e.currentTarget,true)
          }}
          onPointerMove={e => {
            // A newly dealt card can appear under the stationary pointer.
            // Only an actual hover should cover the action prompt with a tooltip.
            if (e.pointerType === 'mouse' && !e.buttons) preview(c, e.currentTarget)
            const start = drag.current
            if (!start || start.id !== e.pointerId || hold.current || start.tip || start.y - e.clientY < 12) return
            hide()
            hold.current = true
            if (d?.beginAim(c.id))
              start.tip = {x:e.clientX, y:e.clientY, seat:targetAt(e.clientX,e.clientY)}
          }}
          onPointerUp={e => {
            if (e.pointerType === 'touch') hide()
            if (drag.current?.id !== e.pointerId) return
            if (drag.current.tip) d?.finishAim(targetAt(e.clientX,e.clientY))
            drag.current = null
          }}
          onLostPointerCapture={e => {
            if (drag.current?.id !== e.pointerId) return
            drag.current = null
            d?.finishAim()
          }}
          onPointerCancel={hide}
          onContextMenu={e => { e.preventDefault(); setPeek(c) }}
          onClick={e => { hide(); if ((e.detail === 0 || !hold.current) && available) d?.selectCard(c.id) }}>
          <CardFace card={c}/>
        </button>
      })}
    </div>
    {d?.aiming && drag.current?.tip &&
      <AimGuide start={drag.current} targets={d.availableTargets} cancel={() => d.finishAim()}/>}
    {visible && <div className="card-detail" id="card-detail" role="tooltip">
      <CardFace card={peek}/>
      <div><h3>{cardLabel(peek)} <small>{note.categoryName}</small></h3>
        <p>{note.description}</p>
        {peek.identitySkillName && <small>{peek.identitySkillName}</small>}
      </div>
    </div>}
  </div>
}

function Center({ play, last, players }: {play?: BattleCue; last?: BattleCue; players: PlayerSnapshot[]}) {
  return <div className="table-center">
    <div className="played" data-fx-center>
      {play && <CardFace kind={play.cardKind} card={play.publicCard} label={play.label}/>}
    </div>
    {last && <span className="latest" aria-live="polite">{describe(last,players,true)}</span>}
  </div>
}

export function Table({ table, viewer, prefs, seats, order, decision, controls, practice }: {
  table: VisibleTable; viewer: number; prefs: Preferences; seats?: RoomSeat[]; order?: number[]
  decision?: Decision; controls: ReactNode; practice?: boolean
}) {
  const { players, current } = table
  const [info, inspect] = useState<number | null>(null)
  const participant = players.find(p => p.seat === info)
  const circle = order?.length === players.length ? order : players.map(p => p.seat)
  const start = circle.indexOf(viewer)
  const self = players.find(p => p.seat === viewer)!
  function name(p: PlayerSnapshot) {
    return seats?.find(s => s.seat === p.seat)?.name || p.name
  }
  function fighter(p: PlayerSnapshot) {
    return <Fighter player={p} prefs={prefs} active={current === p.seat} self={p.seat === viewer}
      decision={decision} name={name(p)} inspect={() => inspect(p.seat)}/>
  }
  return <>
    <section className={'arena ring-' + players.length} aria-label="牌桌">
      {players.filter(p => p !== self).map(p => {
        const spot = (circle.indexOf(p.seat) - start + players.length) % players.length
        return <div className={'station at-' + spot} key={p.seat}>{fighter(p)}</div>
      })}
      <Center play={table.lastCard} last={table.log.at(-1)} players={players}/>
      <div className="instructions">{controls}</div>
    </section>
    <section className="dock" aria-label="我的牌区">
      {fighter(self)}
      {!practice && <div className="my-stats">
        <b className={'my-role ' + self.role}>{self.role ? roles[self.role] : '身份'} {factions[self.factionId ?? '']}</b>
        {self.skills?.filter(s => s.name !== '无').map(s => <button key={s.id ?? s.name} title={s.description}
          onClick={() => inspect(viewer)}>{s.name}</button>)}
      </div>}
      <Hand cards={self.hand} d={decision}/>
      {!practice && <div className="gear" aria-label="我的装备">
        <span>装备 · {self.equipment.length}</span>
        {self.equipment.map(c => <button key={c.id} title={cardLabel(c)} onClick={() => inspect(viewer)}>
          <img alt={c.displayName} src={'/art/Cards/equip-' + c.kind + '.png'}/></button>)}
      </div>}
    </section>
    {participant && <PlayerInfo p={participant} name={name(participant)} prefs={prefs} close={() => inspect(null)}/>}
  </>
}
