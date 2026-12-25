import { useEffect, useRef, useState, type CSSProperties, type ReactNode, type MouseEvent } from 'react'
import { Check, Sword } from 'lucide-react'
import { cardIndex, playedCardName, portrait } from './art'
import { Gear, RolePiles, SkillRail, SortHand } from './PlayerDock'
import { affiliation, displaySeat, equipmentChanges, factionName, generals, seatPosition, seatTitle } from './game/board'
import { playerPiles } from './game/materials'
import { handNotes, markerText, playerNotes } from './game/playerNotes'
import { CardFace, Health, cardLabel } from './BattleCards'
import { JudgmentMarks, PortraitChain, VisibleGear } from './TableMarks'
import { SkinPicker } from './SkinPicker'
import { HandPeek } from './HandPeek'
import { Harvest } from './Harvest'
import backUrl from './effects/zhu-lu-back.webp'
import { DuelSkills } from './DuelSkills'
import { PlayerInfo } from './BattlePlayer'
import { IdentityGuess, LiveRecord } from './BattleTools'
import { canMarkIdentity } from './game/tableTools'
import type { HandOrder } from './game/useTableTools'
import { AimGuide, targetAt, type Aim } from './AimGuide'
import type { BattleCue, CardSnapshot, GameSnapshot, PlayerSnapshot, RoomSeat, RoomView } from './game/protocol'
import type { Decision } from './game/useDecision'
import { centerCards, describe, type VisibleTable } from './game/visible'
import type { Preferences, Profile } from './preferences'
import { api, type CardText } from './transport'

export { CardFace, Health, cardLabel } from './BattleCards'

const seatNumerals = ['', '一','二','三','四','五','六','七','八','九','十','十一','十二']

type FighterProps = {
  profile?: Profile; clock?: ReactNode
  known?: import('./game/protocol').ObservedCard[]
  player: PlayerSnapshot; name: string; prefs: Preferences; active: boolean; decision?: Decision
  inspect: () => void; self?: boolean; viewer: number; game?: GameSnapshot; view?: RoomView
}

function FighterName({name, deputy}: {name: string; deputy?: boolean}) {
  const short = name.split(/[·（(]/)[0].trim()
  return <span className={'vertical-name' + (deputy ? ' deputy-name' : '')} title={name}
    style={short.length > 3 ? {fontSize: 4 / short.length + 'em'} : undefined}>{short}</span>
}

// Opening hands stay private. Draw the common back once for the visible
// stack, using only the public count, even if the room reveals a card later.
function OpponentOpeningHand({count}: {count:number}) {
  const stack = useRef<HTMLCanvasElement>(null)
  useEffect(() => {
    const back = new Image()
    back.onload = () => {
      const canvas = stack.current
      if (!canvas) return
      const width = 200, height = 280
      const gap = Math.floor(width / Math.max(4,count - 1))
      canvas.width = width + gap * (count - 1)
      canvas.height = height
      const ctx = canvas.getContext('2d')
      for (let i = 0; i < count; i++) ctx?.drawImage(back,i * gap,0,width,height)
    }
    back.src = backUrl
    return () => { back.onload = null }
  }, [count])
  return <canvas ref={stack} className="duel-opening-backs" role="img" aria-label={'对手起手牌 ' + count + ' 张'}/>
}

function Fighter({player: p, name, prefs, profile, clock, known, active, decision, inspect, self, viewer, game, view}: FighterProps) {
  const order = decision?.selectedTargets.indexOf(p.seat) ?? -1
  const target = !!decision?.availableTargets.includes(p.seat) && !decision.disabled
  const {primary, secondary} = generals(p, viewer)
  const national = game?.modeKind === 'NationalWarLite'
  const side = game?.wushuang && (self || !p.identityConcealed)
    ? (self ? '己方' : '敌方') : affiliation(p, viewer, game, view?.room)
  const seen = !!(primary || secondary)
  const number = displaySeat(p.seat, game?.tableOrder)
  if (game?.wushuang && game.status === 'AwaitingHumanGeneralSelection' && !p.generalId) {
    return <article className={'fighter' + (self ? ' self' : '')} data-fx-seat={p.seat} aria-label={number + ' 号位 选将中'}>
      <div className="face duel-unassigned"><span><Sword aria-hidden="true"/></span>选将中</div>
    </article>
  }
  const label = number + ' 号位 ' + (seen ? seatTitle(p, viewer, game?.tableOrder) : name)
  const changes = equipmentChanges(p)
  const markable = canMarkIdentity(p,viewer,game) && view?.room.phase === 'Playing'
  const commander = game?.guanduActivity
  const leader = commander && [commander.playerCommanderSeat, commander.opponentCommanderSeat].includes(p.seat)
  const dual = national || !!secondary
  const faction = !seen || (!self && p.identityConcealed) ? undefined : national
    ? (self || p.isFactionRevealed ? p.factionId : undefined)
    : p.factionId || (primary?.revealed ? view?.printedFactions?.[primary.id] : undefined)
  const count = (active || self) && p.handLimit != null ? p.handCount + '/' + p.handLimit : p.handCount
  const quota = active && p.isAlive && p.slashCount != null && p.slashLimit != null &&
    <span className="slash-quota" title="本出牌阶段计入次数的杀 / 通常上限，特定目标或牌的额外许可另算">
      出杀次数 <b>{p.slashCount} / {p.slashLimit === 2147483647 ? '∞' : p.slashLimit}</b>
    </span>
  const rescue = decision?.prompt?.kind === 'RescueDying' &&
    (decision.prompt.targetSeat ?? decision.prompt.sourceSeat) === p.seat
  const prompt = decision?.prompt
  const threatened = !decision?.disabled && prompt && (prompt.kind === 'FireAttackDiscard'
    ? prompt.targetSeat === p.seat : ['FireAttackReveal','RespondDodge','RespondSlash'].includes(prompt.kind) && self)
  const piles = playerPiles(p, viewer)
  const notes = playerNotes(p,viewer,game)
  const nameplate = <span className="fighter-nameplate">
    {faction && <b>{factionName(faction)}</b>}
    {seen && <FighterName name={primary?.name ?? secondary!.name}/>}
    {!!primary && !!secondary && <FighterName name={secondary.name} deputy/>}
    {!self && <HandPeek p={p} confirmed={game?.players.find(now => now.seat === p.seat)}
      name={seen ? seatTitle(p,viewer,game?.tableOrder) : name} count={count} known={known}/>}
  </span>
  const state = [active && 'turn', target && 'available', order >= 0 && 'marked', !p.isAlive && 'fallen',
    self && 'self', p.isFaceDown && p.isAlive && 'turned', dual && 'dual', p.isResting && 'resting', rescue && 'rescue',
    threatened && 'threatened'].filter(Boolean).join(' ')
  return <article className={'fighter ' + state} data-fx-seat={p.seat} data-hp={p.hp}
    aria-label={label} data-active={active} data-faction={faction} data-motion={prefs.effects || undefined}>
    <button type="button" className="face" aria-label={target ? '选择目标 ' + label : '查看 ' + label}
      aria-pressed={target ? order >= 0 : undefined}
      onClick={e => {
        if (!target) return inspect()
        if (e.detail > 1) {
          if (e.detail === 2) decision?.quickConfirm(p.seat)
          return
        }
        decision?.selectTarget(p.seat)
      }}>
      {primary && <img data-fx-portrait alt="" src={portrait(primary.id, prefs.skins, primary.portraitKey)}/>}
      {secondary && <img className="deputy" data-fx-portrait alt="" src={portrait(secondary.id, prefs.skins, secondary.portraitKey)}/>}
      {!seen && <span className="unknown">{national ? '暗将' : p.identityConcealed ? '隐匿' : '待选'}</span>}
      {p.isFaceDown && p.isAlive && <span className="portrait-reverse" role="img" aria-label="武将牌背面朝上">翻面</span>}
      {p.isChained && p.isAlive && <PortraitChain/>}
      {dual && seen && <span className="pair-state">
        <span>{primary?.revealed ? '主' : '主暗'}</span><span>{secondary?.revealed ? '副' : '副暗'}</span>
      </span>}
      {!markable && <span className={'identity-seal ' + (side ? p.role || 'faction' : 'hidden-role')} title={side || '尚未亮明身份'}>
        {leader ? '帅' : p.survivalRank ?? (side ? self || game?.wushuang ? side.slice(0,2) : side[0] : number)}
      </span>}
      {self && nameplate}
      {order >= 0 && <span className="seal-target">{decision!.selectedTargets.length > 1 ? order + 1 : <Check/>}</span>}
      {(rescue || !p.isAlive || p.isResting) && <span className="fallen-seal">{rescue ? '濒死' : p.isResting ? '休整' : '阵亡'}</span>}
      <span className="face-flags">
        {notes.map((n,i) => <span key={i} title={n.title + '　' + n.detail} aria-label={n.title}>
          {n.glyph === '酒' ? '酒+' + (p.alcoholDamageBonus ?? 1) : n.glyph}
        </span>)}
        {changes.length > 0 && <span title={changes.join('、')}>{changes.some(c=>c.includes('废')) ? '废' : '装'}</span>}
        {p.markers?.filter(m => m.count > 0).map((m,i) => {
          const mark = markerText(m)
          return <span key={m.kind + i} title={mark.label}>{mark.glyph}{m.count > 1 && m.count}</span>
        })}
        {p.activeEffects?.map((effect,i,all) => all.findIndex(other => other.skillId === effect.skillId) === i &&
          !p.markers?.some(m => m.name === effect.skillName) && <span key={effect.skillId}
            title={effect.skillName + '　' + effect.description}>{effect.skillName.slice(0,2)}{effect.remainingUses ?? ''}</span>)}
        {piles.slice(0, 2).map((pile,i) => <span key={i} title={pile.name}>{pile.name[0]}{pile.count}</span>)}
      </span>
      <span className="vitals"><Health p={p}/></span>
      {self && <span className="hand-total" title="手牌数 / 手牌上限">{count}</span>}
    </button>
    {self && profile && seen && <SkinPicker profile={profile} primary={primary} secondary={secondary}/>}
    {!self && nameplate}
    {markable && <IdentityGuess key={view.room.id + '/' + viewer + '/' + p.seat} number={number}/>}
    <div className="player-caption">
      <button className="info-button" aria-label={'查看资料 ' + label} onClick={inspect}
        title={number + ' 号位 · ' + name + (side ? ' · ' + side : '')}>
        {seatNumerals[number] ?? number}
      </button>
    </div>
    {clock && <div className="waiting-turn"><span>正在思考 </span><b>{active && game?.phase === 'Play' ? '出牌' : '响应'}</b></div>}
    {(clock || quota) && <div className="fighter-action">
      {clock}
      {quota}
    </div>}
    {!self && p.equipment.length > 0 && <VisibleGear cards={p.equipment} label={label} inspect={inspect}/>}
    {!self && <JudgmentMarks player={p} inspect={inspect}/>}
  </article>
}

function Hand({ cards, d, catalog, handOrder, notes, guidance, reveal }: {
  cards: CardSnapshot[]; d?: Decision; catalog: CardText[]; handOrder?: HandOrder; notes:Map<number,string>
  guidance?:RoomView['handGuidance']; reveal?:number
}) {
  const expanded = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    const card = expanded.current
    if (!card) return
    // A tap near a scroll edge may expose only part of the newly expanded card.
    const observer = new ResizeObserver(() => card.scrollIntoView({block:'nearest',inline:'nearest'}))
    observer.observe(card)
    return () => observer.disconnect()
  }, [reveal])
  const [peek, setPeek] = useState<CardSnapshot>()
  const timer = useRef<number>(0)
  const hold = useRef(false)
  const drag = useRef<(Aim & { moving?:boolean }) | null>(null)
  const [drop, setDrop] = useState<number>()
  const reorder = !!handOrder && !d?.disabled && d?.prompt?.kind === 'PlayCard' && !d.staged && !d.arrangement.active
  const note = peek && catalog.find(info => info.kind === peek.kind)
  const hint = peek && d?.prompt?.kind === 'PlayCard' && !d.hasSelection
    ? guidance?.find(g => g.cardId === peek.id) : undefined
  const visible = !d?.disabled && !d?.aiming && peek && (note || hint) && cards.some(c => c.id === peek.id)
  useEffect(() => () => clearTimeout(timer.current), [])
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
      {cards.map((source,i) => {
        const mark = notes.get(source.id)
        const c = mark && source.skillMarkLabel !== mark ? {...source,skillMarkLabel:mark} : source
        const available = !d?.disabled && d?.availableCards.includes(c.id)
        const selected = d?.selectedCards.includes(c.id)
        const viewAs = available ? d?.viewAs.get(c.id) : undefined
        return <button key={c.id} className={'hand-card' + (available ? ' playable' : '') + (drop === c.id ? ' drop-at' : '')}
          ref={reveal === c.id ? expanded : undefined}
          aria-pressed={!!selected} aria-disabled={!available} aria-label={cardLabel(c)} data-card-id={c.id}
          aria-description={viewAs && cardIndex.has(viewAs) ? '当' + cardIndex.get(viewAs)!.displayName : undefined}
          aria-describedby={visible && peek.id === c.id ? 'card-detail' : undefined}
          aria-keyshortcuts={[i < 9 ? i + 1 : '',reorder ? 'Shift+ArrowLeft Shift+ArrowRight' : ''].join(' ').trim() || undefined}
          onKeyDown={e => {
            if (!reorder || !e.shiftKey || !['ArrowLeft','ArrowRight'].includes(e.key)) return
            e.preventDefault()
            const next = cards[i + (e.key === 'ArrowLeft' ? -1 : 1)]
            if (next) handOrder.move(c.id,next.id)
          }}
          onPointerLeave={hide} onBlur={hide}
          onFocus={e => { if (e.currentTarget.matches(':focus-visible')) preview(c,e.currentTarget) }}
          onPointerDown={e => {
            hide()
            hold.current = false
            if ((available || (reorder && e.pointerType === 'mouse')) && e.button === 0 && e.isPrimary) {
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
            if (!start || start.id !== e.pointerId || start.tip) return
            const dx = Math.abs(e.clientX - start.x)
            const rise = start.y - e.clientY
            // A diagonal drag towards a distant seat may begin horizontally.
            // Once the pointer leaves the card upwards it is no longer sorting.
            const above = available && rise >= 12 && e.clientY < e.currentTarget.getBoundingClientRect().top
            if (above && start.moving) {
              hold.current = start.moving = false
              setDrop(undefined)
            }
            if (reorder && !above && e.pointerType === 'mouse' && (start.moving || (dx > 9 && dx > Math.abs(rise)))) {
              hide()
              hold.current = start.moving = true
              const over = document.elementFromPoint(e.clientX,e.clientY)?.closest<HTMLElement>('.hand-card')
              setDrop(over && over.parentElement === e.currentTarget.parentElement ? Number(over.dataset.cardId) : undefined)
              return
            }
            if (hold.current || !available || rise < 12) return
            hide()
            hold.current = true
            if (d?.beginAim(c.id))
              start.tip = {x:e.clientX, y:e.clientY, seat:targetAt(e.clientX,e.clientY)}
          }}
          onPointerUp={e => {
            if (e.pointerType === 'touch') hide()
            if (drag.current?.id !== e.pointerId) return
            if (reorder && drag.current.moving && drop != null) handOrder.move(c.id,drop)
            setDrop(undefined)
            if (drag.current.tip) d?.finishAim(targetAt(e.clientX,e.clientY))
            drag.current = null
          }}
          onLostPointerCapture={e => {
            if (drag.current?.id !== e.pointerId) return
            drag.current = null
            setDrop(undefined)
            d?.finishAim()
          }}
          onPointerCancel={hide}
          onContextMenu={e => { e.preventDefault(); setPeek(c) }}
          onClick={e => {
            hide()
            if ((e.detail && hold.current) || !available) return
            if (e.detail > 1 && selected) {
              if (e.detail === 2) d?.quickConfirm()
              return
            }
            d?.selectCard(c.id)
          }}>
          <CardFace card={c} viewAs={viewAs}/>
          <span className="hand-tab" aria-hidden="true" style={{'--chars':c.displayName.length} as CSSProperties}>
            {c.displayName}
          </span>
        </button>
      })}
    </div>
    {d?.aiming && drag.current?.tip &&
      <AimGuide start={drag.current} targets={d.availableTargets} cancel={() => d.finishAim()}/>}
    {visible && <div className="card-detail" id="card-detail" role="tooltip">
      <CardFace card={peek} viewAs={d?.viewAs.get(peek.id)}/>
      <div><h3>{cardLabel(peek)} <small>{note?.categoryName}</small></h3>
        {hint && <p className="current-use">{hint.message}</p>}
        {note && <p>{note.description}</p>}
        {peek.identitySkillName && <small>{peek.identitySkillName}</small>}
      </div>
    </div>}
  </div>
}

function Center({ table, game }: {table: VisibleTable; game?: GameSnapshot}) {
  const cards = centerCards(table)
  const last = game?.wushuang && !cards.length ? undefined : table.log.at(-1)
  const important = last?.judgmentOutcome || last?.effectNullified != null || last?.kind === 'FireAttackResult' ||
    last?.kind === 'LightningTransfer'
  const announced = cards.length > 1 && last === cards.at(-1) && !important
  return <div className="table-center">
    <div className="center-plays" data-count={cards.length}>
      {[1,2,3].map(n => <i key={n} data-landing={n} aria-hidden="true"/>)}
      {cards.length ? cards.map((play,i) =>
        <div className="played" key={play.sequence} data-fx-center={i === cards.length - 1 ? '' : undefined}>
          <CardFace kind={play.cardKind} card={play.publicCard} label={playedCardName(play)} revealedSuit={play.revealedSuit}/>
          {(cards.length > 1 || play.kind === 'Judgment') && <span className="played-by" data-play={play.kind}>
            <span>{play.actorName}<i> · </i></span>{play.kind === 'Card' ? '使用' : play.kind === 'PublicReveal' ? '展示' :
              play.kind === 'Judgment' ? '判定' : play.chainDepth ? '无懈 ' + play.chainDepth : '打出'}
          </span>}
        </div>) : <div className="played" data-fx-center/>}
    </div>
    {last && <span className={'latest' + (announced ? ' announced' : '') + (important ? ' verdict' : '')}
      data-outcome={last.effectNullified == null ? undefined : last.effectNullified ? 'counter' : 'restore'}
      aria-live="polite">{describe(last,table.players,true,game)}</span>}
  </div>
}

export function Table({ table, record, viewer, prefs, profile, opponentClock, seats, order, decision, controls, practice, game, view, campaign, handOrder, opening, overlay, overlayHidden }: {
  opponentClock?: ReactNode; table: VisibleTable; record?: BattleCue[]; profile?: Profile; viewer: number; prefs: Preferences; seats?: RoomSeat[]; order?: number[]
  decision?: Decision; controls: ReactNode; opening?: ReactNode; overlay?: ReactNode; overlayHidden?: boolean
  practice?: boolean; game?: GameSnapshot; view?: RoomView; campaign?: boolean; handOrder?: HandOrder
}) {
  const { players, current } = table
  const [info, inspect] = useState<number | null>(null)
  const [catalog, setCatalog] = useState<CardText[]>([])
  const mode = !campaign && view?.room.modeId
  const deckId = view?.room.deckId
  useEffect(() => {
    let active = true
    const request = mode ? api.modeCards(mode,deckId) : api.cards()
    request.then(cards => { if (active) setCatalog(cards) }).catch(() => {})
    return () => { active = false }
  }, [mode,deckId])
  const covered = !!overlay && !overlayHidden
  useEffect(() => { if (covered) inspect(null) }, [covered])
  const participant = players.find(p => p.seat === info)
  const circle = order?.length === players.length ? order : players.map(p => p.seat)
  const start = circle.indexOf(viewer)
  const self = players.find(p => p.seat === viewer)!
  const shanhe = view?.room.modeId === 'campaign:shanhe-battle'
  const duel = !!game?.wushuang
  function name(p: PlayerSnapshot) {
    return seats?.find(s => s.seat === p.seat)?.name || p.name
  }
  function cancelSelection(e:MouseEvent) {
    if (overlay || !decision || decision.disabled || (!decision.hasSelection && !decision.aiming && !decision.arrangement.active) ||
        (e.target instanceof Element && e.target.closest('dialog,input,select,textarea,.identity-seal,.hand-peek-trigger,.hand-peek,.change-skin'))) return
    e.preventDefault()
    e.stopPropagation()
    if (decision.aiming) decision.finishAim()
    else decision.clear()
  }
  function fighter(p: PlayerSnapshot) {
    return <Fighter player={p} prefs={prefs} profile={p.seat === viewer ? profile : undefined} known={table.publicHands?.[p.seat]} active={current === p.seat} self={p.seat === viewer} viewer={viewer} game={game} view={view}
      clock={view?.decisionClock?.seat === p.seat ? opponentClock : null}
      decision={decision} name={name(p)} inspect={() => inspect(p.seat)}/>
  }
  return <>
    <div className="battlefield">
    <section className={'arena ring-' + players.length} data-scenery={players.length >= 8 && !duel && !campaign ? 'river' : undefined}
      aria-label="牌桌" onContextMenuCapture={cancelSelection}>
      {players.filter(p => p !== self).map(p => {
        const spot = (circle.indexOf(p.seat) - start + players.length) % players.length
        const place = seatPosition(players.length, spot)
        return <div className={'station ' + place.className} key={p.seat} inert={covered}
          style={{'--position': place.index, '--slots': place.count} as CSSProperties}>
          {fighter(p)}
          {game?.wushuang && <DuelSkills player={p} tactics={view?.wushuangTactics} inspect={() => inspect(p.seat)}/>}
          {duel && decision?.prompt?.kind === 'OpeningHand' && p.handCount > 0 && <OpponentOpeningHand count={p.handCount}/>}
        </div>
      })}
      <div className="play-space" inert={covered}>
        {table.harvest ? <Harvest harvest={table.harvest} effects={prefs.effects} game={game} viewer={viewer} players={players} decision={decision}/> :
          <Center table={table} game={game}/>}
      </div>
      {opening}
      <div className="instructions" inert={covered}>{controls}</div>
      {overlay}
    </section>
    {game && record && <LiveRecord entries={record} game={game} viewer={viewer} room={duel ? view : undefined}/>}
    </div>
    <section className="dock" data-shanhe={shanhe || undefined} data-duel={duel || undefined}
      inert={covered && decision?.prompt?.kind !== 'OpeningHand'} aria-label="我的牌区" onContextMenuCapture={cancelSelection}>
      {!practice && <Gear self={self} d={decision} inspect={() => inspect(viewer)} hideEmptyMounts={shanhe} duel={duel}/>}
      <JudgmentMarks player={self} self inspect={() => inspect(viewer)}/>
      {self.isAlive || self.hand.length ? <Hand cards={handOrder?.cards ?? self.hand} d={decision} catalog={catalog}
        reveal={shanhe || duel ? decision?.selectedCards.at(-1) : undefined}
        handOrder={handOrder} notes={handNotes(game,self)} guidance={view?.handGuidance}/> :
        <div className="spectating" data-fx-hand>{self.isResting ? '正在休整' : '观战中'} · 仍有 {players.filter(p => p.isAlive).length} 人存活</div>}
      {!practice && handOrder && self.hand.length > 1 && <SortHand order={handOrder} d={decision} catalog={catalog}/>}
      {!practice && <div className="my-stats">
        <RolePiles self={self} inspect={() => inspect(viewer)}/>
        <SkillRail self={self} d={decision} view={view} inspect={() => inspect(viewer)}/>
      </div>}
      {fighter(self)}
    </section>
    {participant && <PlayerInfo player={participant} name={name(participant)} prefs={prefs} viewer={viewer}
      view={view} game={game} catalog={catalog} close={() => inspect(null)}/>}
  </>
}
