import { displaySeat, seatTitle } from './board.ts'
import type { BattleCue, GameSnapshot, PlayerSnapshot } from './protocol.ts'

export interface VisibleTable {
  players: PlayerSnapshot[]
  current: number
  log: BattleCue[]
  lastCard?: BattleCue
  piles?: { draw: number; discard: number }
}

export function latestCard(log: BattleCue[]) {
  return log.findLast(c => c.cardKind && (c.kind === 'Card' || c.kind === 'Response' || c.kind === 'Judgment'))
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
  if (card && cue.publicCard && cue.kind !== 'Judgment') {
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
  return {
    players, piles: table.piles,
    current: cue.kind === 'Turn' ? cue.sourceSeat : table.current,
    log: [...table.log.slice(-63), cue],
    lastCard: card ?? table.lastCard,
  }
}

export function describe(cue: BattleCue, players: PlayerSnapshot[], compact = false, game?: GameSnapshot) {
  const names = cue.targetSeats.map((seat, i) => {
    // A stage transition can change a general's identity at the same seat.
    const p = players.find(p => p.seat === seat)
    if (cue.targetNames?.[i] && p?.isGeneralPublic && !p.identityConcealed) return cue.targetNames[i]
    return p ? seatTitle(p, game?.humanSeat ?? -1, game?.tableOrder) : displaySeat(seat, game?.tableOrder) + '号位'
  })
  const targets = compact && names.length > 1 ? names.length + ' 名角色' : names.join('、')
  const actor = cue.actorName
  switch (cue.kind) {
    case 'Damage': case 'HpLoss': case 'Recovery': return targets + ' 体力 ' + cue.label
    case 'Turn': return cue.label
    case 'Card': return actor + ' · ' + cue.label + (targets ? ' → ' + targets : '')
    case 'Response': case 'Stage': return actor + ' ' + cue.label
    case 'Skill': case 'Weapon': return actor + ' 发动 ' + cue.label
    case 'Judgment': return actor + ' 判定 · ' + cue.label
    case 'Draw': return actor + ' 摸牌 × ' + cue.drawCount
    case 'Death': case 'Rescued': case 'Dying': return (targets || actor) + ' ' + cue.label
    default: return actor + ' · ' + cue.label
  }
}
