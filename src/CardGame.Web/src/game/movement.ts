import type { BattleCue, PlayerSnapshot } from './protocol.ts'

export const targetMove = (cue: BattleCue) => !cue.harvest && !!cue.originZone &&
  (cue.kind === 'CardTransfer' || cue.kind === 'CardDiscard' || cue.kind === 'CardRemoved')

// The public feed identifies field cards, never a particular hidden hand
// slot. The next authoritative snapshot supplies private hand faces.
export function moveTargetCard(players: PlayerSnapshot[], cue: BattleCue,
  viewer?: number, confirmed?: PlayerSnapshot[]) {
  const id = cue.originZone === 'Hand' ? undefined : cue.publicCardId ?? cue.publicCard?.id
  return players.map(p => {
    if (p.seat === cue.sourceSeat) {
      if (cue.originZone === 'Hand') return { ...p, handCount: Math.max(0, p.handCount - 1) }
      if (id == null) return p
      return cue.originZone === 'Equipment'
        ? { ...p, equipment: p.equipment.filter(c => c.id !== id) }
        : { ...p, judgment: p.judgment.filter(c => c.id !== id) }
    }
    if (cue.kind !== 'CardTransfer' || p.seat !== cue.targetSeats[0]) return p
    // Practice has no next seat snapshot, only the explicitly public field card.
    const received = p.seat === viewer && id != null && (confirmed
      ? confirmed.find(owner => owner.seat === viewer)?.hand.find(c => c.id === id)
      : cue.publicCard?.id === id && !cue.publicCard.isBone && cue.publicCard)
    const hand = received && !p.hand.some(c => c.id === id) ? [...p.hand, received] : p.hand
    return { ...p, hand, handCount: p.handCount + 1 }
  })
}
