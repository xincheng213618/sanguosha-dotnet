import type { BattleCue } from '../game/protocol'
import { targetMove } from '../game/movement.ts'

export interface BattleAnchors {
  getSeat: (seat: number) => HTMLElement | null
  getCenter: (incoming?: BattleCue) => HTMLElement | null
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

export const bladeTiming = { start:0.175, impact:0.56 }
const cardFlight = 0.26

// All times in seconds. "next" starts the following action during the previous one's
// trailing particles. Contact, not the end of a fade, is the synchronization point.
function timing(cue: BattleCue): [impact: number, next: number, end: number] {
  // Practice uses next directly. Live play fits these DOM flights to the
  // corresponding recipient and any server deadline in spaceActions.
  if (cue.harvest) return [0, cue.harvest.stage === 'Open' ? seconds.draft :
    cue.harvest.stage === 'Pick' ? seconds.aiPick : 0, 0]
  if (targetMove(cue)) return [0.55, 0.68, 0.78]
  if (cue.kind === 'PublicReveal' && cue.cardKind) return [0.22, 0.79, 0.81]
  if (cue.kind === 'LightningTransfer') return [0.46, 0.62, 0.7]
  if (cue.kind === 'FireAttackResult') return [0.02, 0.42, 0.45]
  if (cue.kind === 'FaceState') return [0.02, 0.61, 0.62]
  if (cue.kind === 'ChainState') return [0.02, 0.16, 0.38]
  if (cue.kind === 'Judgment' && cue.judgmentStage && cue.judgmentStage !== 'Resolved') return [0.01, 0.57, 0.62]
  if (cue.kind === 'Response' && cue.duelOpponentSeat != null) return [0.24,0.63,0.87]
  if (cue.kind === 'Card' || cue.kind === 'Response') {
    switch (cue.cardKind) {
      case 'Duel': return [0.26, 0.72, 0.94]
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
    case 'Card': return isSlash(cue.cardKind)
      ? [cardFlight, bladeTiming.impact, 0.72]
      : [cardFlight, 0.35, 0.58]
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

// How long a play occupies the table is independent of particle/flight speed.
const seconds = { human:0.35, ai:0.6, skill:0.45, result:0.35, draw:0.3,
  move:0.5, draft:0.42, aiPick:0.6, close:0, judgment:0.74, reveal:0.55 }
const paintingRate = 1.55
export const playedCard = (cue: BattleCue) => cue.kind === 'Card' || cue.kind === 'Response'
export const tableResult = (cue: BattleCue) => !!cue.harvest || targetMove(cue) ||
  cue.kind === 'Judgment' || cue.kind === 'LightningTransfer' || cue.kind === 'FireAttackResult' ||
  cue.kind === 'ChainState' || cue.kind === 'FaceState' || cue.kind === 'PublicReveal' && !!cue.cardKind ||
  cue.kind === 'Draw' && !!cue.drawCount
export const healthChange = (cue: BattleCue) => !!cue.hpDelta ||
  cue.kind === 'Death' || cue.kind === 'Dying' || cue.kind === 'Rescued'
export type LiveSequence = ReturnType<typeof liveSequence>

interface Action { index: number; type: keyof typeof seconds }

function place(beat: Beat, impact: number) {
  const shift = impact - beat.impact
  beat.start = Math.max(0, beat.start + shift)
  beat.next += shift
  beat.end += shift
  beat.impact = impact
}

// Fit consequences into their own play. For AI attacks the first HP change
// lands with the blade, leaving time to see the result before the next input.
function spaceActions(beats: Beat[], actions: Action[]) {
  let start = 0
  for (const [n, { index, type }] of actions.entries()) {
    const cue = beats[index].cue
    const arrival = start + (type === 'result' || tableResult(cue) && type !== 'draw' ? timing(cue)[0] : cardFlight)
    if (n === 0) {
      for (let i = 0; i < index; i++) place(beats[i], arrival * (i + 1) / (index + 1))
    }
    place(beats[index], arrival)
    const end = start + seconds[type] * paintingRate
    const count = (actions[n + 1]?.index ?? beats.length) - index - 1
    const hit = start + bladeTiming.impact
    for (let i = 1; i <= count; i++) {
      const impact = type === 'ai'
        ? hit + (end - 0.14 * paintingRate - hit) * (i - 1) / Math.max(1, count - 1)
        : arrival + (end - arrival) * i / count
      place(beats[index + i], impact)
    }
    start = end
  }
  return start
}

interface PlaybackOptions {
  aiSeats?: ReadonlySet<number>
  leadSeconds?: number
  budgetSeconds?: number
}

// Keep every played card, reply and public pick. Coalesce bookkeeping between
// plays into the next impact so a long list of passive triggers doesn't stall
// the user's turn. No elapsed time here advances the game or submits a command.
export function liveSequence(cues: BattleCue[], viewer: number, localDecision: boolean,
  { aiSeats, leadSeconds = 0, budgetSeconds = Infinity }: PlaybackOptions = {}) {
  const beats: Beat[] = []
  const actions: Action[] = []
  const firstPlay = cues.find(playedCard)
  const aiOpens = firstPlay && aiSeats?.has(firstPlay.sourceSeat)
  let next = 0, first = 0
  for (const [i, cue] of cues.entries()) {
    const skill = cue.kind === 'Skill' || cue.kind === 'Weapon'
    const launch = i === 0 && cue.sourceSeat === viewer && skill
    const ai = aiSeats?.has(cue.sourceSeat)
    const following = cues[i + 1]
    // A view-as skill leading into a play needs its own name and voice.
    // Keep passive tactic chains grouped with the action they modify.
    const beforePlay = following && following.sourceSeat === cue.sourceSeat && playedCard(following)
    const finalSkill = !following && actions.length > 0
    const showSkill = skill && !cue.skillId?.startsWith('wushuang:tactic-') &&
      (launch && aiOpens || ai && (beforePlay || finalSkill))
    const health = healthChange(cue)
    // Declining a response can start a batch with damage from the previous
    // card. It needs a separate impact before the next AI play or shop opens.
    let type: Action['type'] | undefined
    if (playedCard(cue)) type = ai ? 'ai' : 'human'
    else if (cue.harvest) type = cue.harvest.stage === 'Close' ? 'close'
      : cue.harvest.stage === 'Pick' && aiSeats?.has(cue.targetSeats[0]) ? 'aiPick' : 'draft'
    else if (targetMove(cue) || cue.kind === 'LightningTransfer') type = 'move'
    else if (cue.kind === 'PublicReveal' && cue.cardKind) type = 'reveal'
    else if (cue.kind === 'Judgment') type = !cue.judgmentStage || cue.judgmentStage === 'Resolved' ? 'judgment' : 'result'
    else if (cue.kind === 'FireAttackResult' || cue.kind === 'FaceState') type = 'result'
    else if (cue.kind === 'ChainState' && !actions.length) type = 'result'
    else if (showSkill) type = 'skill'
    else if (health && !actions.length) type = 'result'
    else if (cue.kind === 'Draw' && cue.drawCount) type = 'draw'
    const result = health || cue.kind === 'ChainState' || cue.kind === 'ChainPropagation'
    const coalesce = i < cues.length - 3 || skill && following && actions.length > 0
    if (!type && !result && !launch && coalesce) continue
    const beat = schedule(cue, next)
    if (type) actions.push({index:beats.length, type})
    if (first !== i) beat.group = cues.slice(first, i + 1)
    first = i + 1
    next = beat.next
    beats.push(beat)
  }

  const duration = actions.length ? spaceActions(beats, actions) : 0
  const rate = actions.length ? paintingRate
    : Math.max(paintingRate, (beats.at(-1)?.impact ?? 0) / (localDecision ? 0.36 : 0.78))
  const delay = rate * leadSeconds
  const contact = delay + Math.max(duration, beats.at(-1)?.impact ?? 0)
  for (const beat of beats) {
    beat.start += delay
    beat.impact += delay
    beat.next += delay
    beat.end += delay
  }
  // A timed human prompt can reserve less than the full sequence, e.g.
  // after network latency. Never spend the player's own response time.
  return { beats, rate: Math.max(rate, contact / budgetSeconds), contact }
}
