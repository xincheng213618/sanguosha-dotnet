import type { BattleCue, CardSnapshot, GameSnapshot, LanAction, PendingDecision } from './protocol.ts'

export interface HarvestSlot {
  card: CardSnapshot
  takenBy?: number
}

// Fit whole faces at their printed ratio; keep a touch-sized scrollable row
// if a shallow landscape table cannot fit them all at once.
export function harvestLayout(width: number, height: number, count: number, limit = 126) {
  if (!count) return { columns:0, width:0 }
  let columns = count, face = 0
  for (let rows = 1; rows <= count; rows++) {
    const n = Math.ceil(count / rows)
    const fit = Math.min(limit, (width - 6 * (n - 1)) / n, (height - 6 * (rows - 1)) / rows * 5 / 7)
    // Prefer a single row to a small gain in scale. When wrapping, balance
    // the rows rather than leaving one card alone below a nearly full line.
    if (fit > face * 1.1 || face < 44 && fit > face) { columns = n; face = fit }
  }
  if (face < 44) {
    const rows = Math.min(count, Math.max(1, Math.floor((height + 6) / 68)))
    columns = Math.ceil(count / rows)
    face = Math.max(44, Math.min(62, (height - 6 * (rows - 1)) / rows * 5 / 7))
  }
  return { columns, width: Math.floor(face) }
}

export interface HarvestState {
  key: number
  slots: HarvestSlot[]
  picker?: number
  pickup?: { id: number; seat: number; sequence: number }
}

// A reply can contain the complete draft, or several rounds of the same use.
// During playback only the current public event may reveal who took a card.
export function harvestImpact(current: HarvestState | undefined, cue: BattleCue): HarvestState | undefined {
  const event = cue.harvest
  if (!event) return current
  if (event.stage === 'Open')
    return event.cards?.length ? { key: event.key, slots: event.cards.map(card => ({card})) } : undefined
  if (!current || current.key !== event.key) return current
  if (event.stage === 'Close') return undefined
  const slot = event.slot != null ? current.slots[event.slot] : undefined
  const seat = cue.targetSeats[0]
  if (!slot || seat == null || slot.takenBy != null) return current
  return {
    key: current.key, pickup: {id:slot.card.id, seat, sequence:cue.sequence},
    slots: current.slots.map(s => s === slot ? {...s, takenBy:seat} : s),
  }
}

// At rest the server owns the current picker and remaining faces. A shortened
// cue tail or a pre-animation server can still offer every legal public card.
export function harvestSnapshot(game: GameSnapshot, cues: BattleCue[]): HarvestState | undefined {
  const prompt = game.pendingDecision?.kind === 'SelectHarvestCard' ? game.pendingDecision : undefined
  const picker = game.harvestPickerSeat ?? prompt?.playerSeat
  if (picker == null) return undefined
  const live = (game.publicRevealedCards ?? []).filter(c => !prompt || !prompt.validCardIds.length ||
    prompt.validCardIds.includes(c.id))
  if (!live.length) return undefined
  const recent = cues.reduce<HarvestState | undefined>(harvestImpact, undefined)
  const remaining = recent?.slots.filter(s => s.takenBy == null)
  if (recent && remaining?.length && remaining.every(s => live.some(c => c.id === s.card.id)) &&
    (!prompt || remaining.length === live.length))
    return { key:recent.key, slots:recent.slots, picker }
  return { key:0, picker, slots:live.map(card => ({card})) }
}

// Never synthesize a choice ID from an entity or translated label.
export function harvestAction(slot: HarvestSlot, picker: number | undefined, viewer: number,
  prompt: PendingDecision | null | undefined, actions: LanAction[]) {
  if (slot.takenBy != null || picker !== viewer || prompt?.kind !== 'SelectHarvestCard' ||
      prompt.playerSeat !== viewer || prompt.validCardIds.length && !prompt.validCardIds.includes(slot.card.id)) return
  const options = actions.filter(a => a.fixedCardIds.length === 1 && a.fixedCardIds[0] === slot.card.id &&
    !a.fixedTargetSeats.length && !a.maxCards && !a.maxTargets && !a.isDecline)
  if (options.length === 1) return options[0].id
}
