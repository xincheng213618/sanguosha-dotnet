import { displaySeat, seatTitle } from './board.ts'
import { harvestImpact, type HarvestState } from './harvest.ts'
import { moveTargetCard, targetMove } from './movement.ts'
import type { BattleCue, GameSnapshot, PlayerSnapshot } from './protocol.ts'

export interface VisibleTable {
  players: PlayerSnapshot[]
  viewer?: number
  current: number
  log: BattleCue[]
  lastCard?: BattleCue
  harvest?: HarvestState
  piles?: { draw: number; discard: number }
}

export function latestCard(log: BattleCue[]) {
  return log.findLast(c => c.cardKind && (c.kind === 'Card' || c.kind === 'Response' || c.kind === 'Judgment' || c.kind === 'PublicReveal'))
}

// A reply belongs next to the initiating play while it is on the table.
// Never recover a face from a player's hand, or bridge a turn or a missing tail.
export function centerCards({ log, lastCard }: VisibleTable) {
  if (!lastCard) return []
  const boundary = log.findLast(c => c.kind === 'Card' || c.kind === 'Turn' || c.kind === 'Stage' || c.harvest?.stage === 'Close')
  if (boundary && boundary.sequence > lastCard.sequence) return []
  if (boundary?.kind === 'Card' && boundary.cardKind && boundary.sequence < lastCard.sequence &&
      lastCard.kind !== 'Card' && (lastCard.kind !== 'PublicReveal' || boundary.cardKind === 'FireAttack'))
    return [boundary, lastCard]
  return [lastCard]
}

// A selection reply can also include several AI turns. Reveal the roster now,
// keeping gear, deaths and role reveals in the order of their public events.
export function opening(players: PlayerSnapshot[], cues: BattleCue[], viewer: number) {
  return players.map(p => {
    const hit = cues.find(c => c.remainingHp != null && c.targetSeats[0] === p.seat)
    return {
      ...p, isAlive: true, hp: hit ? hit.remainingHp! - (hit.hpDelta ?? 0) : p.hp,
      role: p.seat === viewer || p.role === 'Lord' ? p.role : null,
      isRoleRevealed: p.role === 'Lord', equipment: [], judgment: [], isChained: false, hasAlcoholEffect: false,
    }
  })
}

// Changes to the public feed are staged independently of authoritative rules.
// Never infer a used card from private hand deltas or messages.
export function impact(table: VisibleTable, cue: BattleCue, confirmed?: PlayerSnapshot[]): VisibleTable {
  let players = table.players
  const target = cue.targetSeats[0] ?? cue.sourceSeat
  if (cue.kind === 'Stage') {
    // Reveal the new face at the stage boundary. Later damage and card
    // movements in the same reply still belong to their own cues.
    const next = confirmed?.find(p => p.seat === target && p.isGeneralPublic && !p.identityConcealed)
    if (next) players = players.map(p => p.seat === target ? {
      ...p, generalId: next.generalId, generalName: next.generalName, portraitKey: next.portraitKey,
      isGeneralPublic: true, skills: next.skills,
    } : p)
  }
  if (cue.remainingHp != null || cue.kind === 'Death') {
    const reveal = cue.kind === 'Death' && confirmed?.find(p => p.seat === target && p.isRoleRevealed)
    players = players.map(p => p.seat === target ? {
      ...p, hp: cue.remainingHp ?? p.hp, maxHp: cue.maximumHp ?? p.maxHp,
      ...(reveal && { role: reveal.role, isRoleRevealed: true }),
      isAlive: p.isAlive && cue.kind !== 'Death',
    } : p)
  }
  const card = latestCard([cue])
  if (card && cue.publicCard && (cue.kind === 'Card' || cue.kind === 'Response')) {
    const id = cue.publicCard.id
    players = players.map(p => p.seat === cue.sourceSeat && p.hand.some(c => c.id === id)
      ? { ...p, handCount: Math.max(0, p.handCount - 1), hand: p.hand.filter(c => c.id !== id) } : p)
    if (cue.kind === 'Card' && confirmed) {
      players = players.map(p => {
        if (p.seat !== cue.sourceSeat && !cue.targetSeats.includes(p.seat)) return p
        const final = confirmed.find(owner => owner.seat === p.seat)
        if (!final) return p
        const equipment = final.equipment.find(c => c.id === id)
        if (equipment) return { ...p, equipment: [...p.equipment.filter(c =>
          c.id !== id && (!equipment.occupiedEquipmentSlot || equipment.occupiedEquipmentSlot !== c.occupiedEquipmentSlot)), equipment] }
        const judgment = final.judgment.find(c => c.id === id)
        if (judgment) return { ...p, judgment: [...p.judgment.filter(c => c.id !== id), judgment] }
        return p
      })
    }
  }
  if (targetMove(cue)) players = moveTargetCard(players, cue, table.viewer, confirmed)
  const harvest = harvestImpact(table.harvest, cue)
  const pickup = harvest?.pickup
  if (harvest !== table.harvest && pickup?.sequence === cue.sequence) {
    players = players.map(p => {
      if (p.seat !== pickup.seat) return p
      const own = table.viewer === pickup.seat && harvest?.slots.find(s => s.card.id === pickup.id)?.card
      const hand = own && !p.hand.some(c => c.id === own.id) ? [...p.hand, own] : p.hand
      return { ...p, handCount:p.handCount + 1, hand }
    })
  }
  return {
    players, viewer:table.viewer, piles: table.piles, harvest,
    current: cue.kind === 'Turn' ? cue.sourceSeat : table.current,
    log: [...table.log.slice(-63), cue],
    lastCard: card ?? table.lastCard,
  }
}

// The tabs select seats. Body text identifies a public general and only
// needs a number when both seats use the same name or the name is hidden.
export function recordName(game: GameSnapshot | undefined, seat: number, name: string) {
  if (!game?.wushuang || seat < 0) return name
  const number = displaySeat(seat,game.tableOrder)
  const player = game.players.find(p => p.seat === seat)
  if (!player?.isGeneralPublic || player.identityConcealed || !name || /^\d+\s*号位$/.test(name))
    return number + '号位'
  const duplicate = game.players.some(p => p.seat !== seat && p.isGeneralPublic && !p.identityConcealed && p.generalName === name)
  return name + (duplicate ? '（' + number + '）' : '') + (seat === game.wushuang.seat ? '（你）' : '')
}

export function describe(cue: BattleCue, players: PlayerSnapshot[], compact = false, game?: GameSnapshot) {
  const duel = !compact && !!game?.wushuang
  function participant(seat: number, name: string) {
    return duel ? recordName(game,seat,name) : name
  }
  const names = cue.targetSeats.map((seat, i) => {
    // A stage transition can change a general's identity at the same seat.
    const p = players.find(p => p.seat === seat)
    if (cue.targetNames?.[i] && p?.isGeneralPublic && !p.identityConcealed) return participant(seat, cue.targetNames[i])
    return p ? participant(seat, seatTitle(p, game?.humanSeat ?? -1, game?.tableOrder)) : displaySeat(seat, game?.tableOrder) + '号位'
  })
  const targets = compact && names.length > 1 ? names.length + ' 名角色' : names.join('、')
  const actor = participant(cue.sourceSeat, cue.actorName)
  if (cue.harvest?.stage === 'Pick') return targets + ' 从五谷丰登' + cue.label
  if (cue.harvest?.stage === 'Open') return '五谷丰登 · 亮出 ' + cue.harvest.cards?.length + ' 张牌'
  if (cue.harvest?.stage === 'Close') return '五谷丰登 · 结算完毕'
  if (targetMove(cue)) {
    const source = players.find(p => p.seat === cue.originSeat)
    const by = source && participant(source.seat, seatTitle(source, game?.humanSeat ?? -1, game?.tableOrder))
    if (cue.kind === 'CardTransfer') return (targets || by || '') + ' 从 ' + actor + ' 处' + cue.label
    if (cue.kind === 'CardRemoved') return actor + ' 的' + cue.label
    const card = cue.label.replace(/^弃置/, '')
    return by ? by + ' 弃置了 ' + actor + ' 的' + card : actor + ' 的' + card + '被弃置'
  }
  switch (cue.kind) {
    case 'Damage': case 'HpLoss': case 'Recovery':
      return (duel && cue.sourceSeat >= 0 && !cue.targetSeats.includes(cue.sourceSeat) ? actor + ' → ' : '') + targets + ' 体力 ' + cue.label
    case 'Turn': return duel ? actor + '的回合' : cue.label
    case 'Card': return duel ? actor + (targets ? ' 对 ' + targets : '') + ' 使用【' + cue.label + '】'
      : actor + ' · ' + cue.label + (targets ? ' → ' + targets : '')
    case 'DuelNotice': return actor + ' ' + cue.label
    case 'Response': case 'PublicReveal': case 'Stage': return actor + ' ' + cue.label
    case 'Skill': case 'Weapon': return actor + ' 发动 ' + cue.label
    case 'Judgment': return actor + ' 判定 · ' + cue.label
    case 'Draw': return actor + ' 摸牌 × ' + cue.drawCount
    case 'Death': case 'Rescued': case 'Dying': return (targets || actor) + ' ' + cue.label
    default: return actor + ' · ' + cue.label
  }
}
