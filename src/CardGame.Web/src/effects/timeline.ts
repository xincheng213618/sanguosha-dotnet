import type { BattleCue } from '../game/protocol'

export interface BattleAnchors {
  getSeat: (seat: number) => HTMLElement | null
  getCenter: () => HTMLElement | null
  getHand: () => HTMLElement | null
  getViewerSeat?: () => number
  portrait: (seat: number) => string | undefined
  cardArt: (kind: string) => string | undefined
}

export interface BattleDirectorOptions extends BattleAnchors {
  /** Commit a visible card, HP pip, or log line. Never used to submit a rule input. */
  onImpact: (cue: BattleCue, scrubbing: boolean, group?: BattleCue[]) => void
  onIdle: () => void
  /** Playback or scrubbing of the practice sequence only. */
  onProgress?: (value: number) => void
}

export interface BattleDirector {
  preparePortrait(seat: number, actor: string, skills: string[]): void
  enqueue(sequence: LiveSequence): void
  clear(): void
  destroy(): void
  setSpeed(multiplier: number): void
  /** Set an optional absolute position and hold until setSpeed receives a positive value. */
  preview(cues: BattleCue[], progress?: number): void
}

export interface Beat {
  cue: BattleCue
  group?: BattleCue[]
  start: number
  impact: number
  next: number
  end: number
}

export const clamp = (x: number) => Math.max(0, Math.min(x, 1))

export function isSlash(kind?: string | null) {
  return kind === 'Slash' || kind === 'ThunderSlash' || kind === 'FireSlash' || kind === 'ColdSlash'
}

// All times in seconds. "next" starts the following action during the previous one's
// trailing particles. Contact, not the end of a fade, is the synchronization point.
function timing(cue: BattleCue): [impact: number, next: number, end: number] {
  if (cue.kind === 'Card' || cue.kind === 'Response') {
    switch (cue.cardKind) {
      case 'ArrowBarrage': return [0.26, 0.81, 1.06]
      case 'IronChain': return [0.26, 0.75, 0.98]
      case 'FireAttack': return [0.26, 0.71, 0.97]
      case 'Nullification': return [0.24, 0.69, 0.92]
      case 'PeachGarden': return [0.26, 0.73, 1.14]
      case 'BarbarianAssault': return [0.26, 0.78, 1.06]
    }
  }
  switch (cue.kind) {
    case 'Judgment': return [0.55, 0.91, 1.05]
    case 'Card': return isSlash(cue.cardKind) || cue.cardKind === 'Duel'
      ? [0.26, 0.56, 0.72]
      : [0.26, 0.35, 0.58]
    case 'Response': return [0.24, 0.3, 0.6]
    case 'Damage':
    case 'HpLoss': return [0.045, 0.34, 0.84]
    case 'Recovery':
    case 'Rescued': return [0.09, 0.35, 0.85]
    case 'Death': return [0.21, 0.51, 0.92]
    case 'Stage': return [0.16, 1.04, 1.23]
    case 'Dying': return [0.08, 0.25, 0.54]
    case 'Skill':
    case 'Weapon': return [0.22, 0.7, 0.9]
    case 'ChainPropagation': return [0.27, 0.27, 0.47]
    case 'Draw': return [0.25, 0.26, 0.39]
    case 'Turn': return [0.03, 0.13, 0.42]
    default: return [0, 0.045, 0.1]
  }
}

export function schedule(cue: BattleCue, start: number): Beat {
  const [impact, next, end] = timing(cue)
  return { cue, start, impact: start + impact, next: start + next, end: start + end }
}

// The desktop client's normal reading pace was 350 ms per visible AI move.
// Card contacts use that clock even when motion is turned off.
const readingSeconds = 0.35
const paintingRate = 1.55
export const playedCard = (cue: BattleCue) => cue.kind === 'Card' || cue.kind === 'Response'
export type LiveSequence = ReturnType<typeof liveSequence>

// Card arrivals are fixed. Fit any intervening hits into that interval while
// allowing their particles to overlap. A multi-target attack must not speed
// up every other card's flight or cut-in in the same turn.
function spaceCards(beats: Beat[], cards: number[]) {
  const interval = readingSeconds * paintingRate
  const flight = Math.min(beats[cards[0]].impact, interval / 2)
  let previous = -1, start = 0
  for (let turn = 0; turn <= cards.length; turn++) {
    const index = cards[turn] ?? beats.length - 1
    const end = turn * interval + (turn < cards.length ? flight : 0)
    for (let i = previous + 1; i <= index; i++) {
      const beat = beats[i]
      const impact = i === index ? end : start + (end - start) * (i - previous) / (index - previous)
      const shift = impact - beat.impact
      beat.start = Math.max(0, beat.start + shift)
      beat.next += shift
      beat.end += shift
      beat.impact = impact
    }
    start = end
    previous = index
  }
}

// Keep every played card, reply and public pick. Coalesce bookkeeping between
// plays into the next impact so a long list of passive triggers doesn't stall
// the user's turn. No elapsed time here advances the game or submits a command.
export function liveSequence(cues: BattleCue[], viewer: number, localDecision: boolean, leadSeconds = 0,
  budgetSeconds = Infinity) {
  const beats: Beat[] = []
  const cards: number[] = []
  let next = 0, first = 0, picks = 0
  for (const [i, cue] of cues.entries()) {
    const launch = i === 0 && cue.sourceSeat === viewer &&
      (cue.kind === 'Skill' || cue.kind === 'Weapon')
    const play = playedCard(cue)
    const result = cards.length > 0 && (cue.hpDelta || cue.kind === 'Judgment' || cue.kind === 'Death')
    if (!play && !result && !launch && !cue.harvest && i < cues.length - 3) continue
    const beat = schedule(cue, next)
    if (play) cards.push(beats.length)
    if (first !== i) beat.group = cues.slice(first, i + 1)
    first = i + 1
    if (cue.harvest?.stage === 'Pick') picks++
    if (!cue.harvest) next = beat.next
    beats.push(beat)
  }

  if (cards.length) spaceCards(beats, cards)
  const rate = cards.length ? paintingRate
    : Math.max(paintingRate, (beats.at(-1)?.impact ?? 0) / (localDecision ? 0.36 : 0.78))
  const stagger = Math.min(0.42, 0.72 / Math.max(1, picks - 1))
  let delay = rate * leadSeconds, contact = 0
  for (const beat of beats) {
    const harvest = beat.cue.harvest
    if (harvest) {
      // The table animates the actual public card, including the last pickup
      // before Close. Stagger simultaneous picks instead of hiding the draft.
      beat.start = beat.impact = beat.start + delay
      const hold = harvest.stage === 'Pick' ? (--picks ? stagger : 0.42) : harvest.stage === 'Open' ? 0.09 : 0
      delay += rate * hold
      contact = beat.impact + rate * hold
      beat.end = beat.next = beat.start
    } else {
      beat.start += delay
      beat.impact += delay
      beat.next += delay
      beat.end += delay
      contact = beat.impact
    }
  }
  if (cards.length) contact = Math.max(contact, delay + cards.length * readingSeconds * rate)
  // A timed human prompt can reserve less than the full sequence, e.g.
  // after network latency. Never spend the player's own response time.
  return { beats, rate: Math.max(rate, contact / budgetSeconds), contact }
}
