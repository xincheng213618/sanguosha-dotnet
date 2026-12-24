// The JSON contract of CardGame.Lan. Numeric seats are zero-based and card IDs
// identify individual physical cards. All player data belongs to this viewer.

export interface LanMode {
  id: string
  name: string
  playerCount: number
  deckId?: string
}

export type RoomPhase = 'Waiting' | 'Playing' | 'Completed' | 'Faulted'
export type RoomSeatKind = 'Empty' | 'Human' | 'Ai'

export interface RoomSeat {
  seat: number
  kind: RoomSeatKind
  name: string
  ready: boolean
  isHost: boolean
  canRelease?: boolean
}

export interface RoomSummary {
  id: string
  name: string
  modeId: string
  modeName: string
  capacity: number
  humans: number
  ai: number
  phase: RoomPhase
}

export interface RoomConnection {
  roomId: string
  token: string
  seat: number
}

export interface JoinRoomResult {
  connection: RoomConnection
  view: RoomView
}

export interface RoomReply {
  accepted: boolean
  error: string | null
  view: RoomView
}

export interface RoomView {
  room: RoomSummary
  version: number
  viewerSeat: number
  isHost: boolean
  seats: RoomSeat[]
  game: GameSnapshot | null
  actions: LanAction[]
  messages: string[]
  cues: BattleCue[]
}

export interface CreateRoomRequest {
  name: string
  playerName: string
  modeId: string
  protocolVersion?: number
}

export interface JoinRoomRequest {
  playerName: string
  seat?: number
  protocolVersion?: number
}

export interface RoomEditRequest {
  expectedVersion: number
  operation: 'ready' | 'ai:add' | 'ai:remove' | 'ai:fill' | 'start' | 'seat:release'
  seat?: number
  ready?: boolean
}

export interface RoomInput {
  requestId: string
  expectedRevision: number
  promptId: number
  actionId: string
  cardIds: number[]
  targetSeats: number[]
}

export type Suit = 'Spade' | 'Heart' | 'Club' | 'Diamond' | 'None'
export type Role = 'Lord' | 'Loyalist' | 'Rebel' | 'Renegade' | 'TeamA' | 'TeamB' | 'Contestant'

export interface CardSnapshot {
  id: number
  kind: string
  suit: Suit
  rank: number
  displayName: string
  rankText: string
  occupiedEquipmentSlot?: string
  isBone?: boolean
  identityKind?: string
  identitySkillName?: string
  skillMarkLabel?: string
  publicHandOwnerSeat?: number
}

export interface GeneralSkill {
  id: string | null
  name: string
  description: string
  contentId?: string
  tags?: string
  executionForms?: string
  actionForms?: string
  viewAsOpportunities?: { outputKind: string; inputKinds: string[]; inputSuits: Suit[]; forPlay: boolean; forResponse: boolean }[]
  selectionWeights?: Partial<Record<Role, number>> | null
  revealWeights?: { base: number; wounded: number; emptyHand: number; repeatedSlash: number } | null
}

export interface GeneralChoice {
  id: string
  name: string
  factionId?: string | null
  baseHp: number
  skills: GeneralSkill[]
}

export interface PlayerSnapshot {
  seat: number
  name: string
  isHuman: boolean
  role: Role | null
  isRoleRevealed: boolean
  generalId: string
  generalName: string
  portraitKey: string
  hp: number
  maxHp: number
  isAlive: boolean
  isGeneralPublic: boolean
  hasAlcoholEffect: boolean
  isChained: boolean
  isFaceDown?: boolean
  armor?: number
  handCount: number
  handLimit?: number
  viewerCanUseHand?: boolean
  hand: CardSnapshot[]
  equipment: CardSnapshot[]
  judgment: CardSnapshot[]
  factionId?: string
  isFactionRevealed?: boolean
  skills?: GeneralSkill[]
  markers?: { kind: string; name: string; count: number }[]
  activeEffects?: {
    skillId: string; skillName: string; description: string; sourceSeat: number; expiry: string
    remainingUses: number | null; sourceSeatDisplayNumber: number | null
  }[]
  privateReserveCount?: number
  privateReserveCards?: CardSnapshot[]
  woodenOxGrainCount?: number
  woodenOxGrain?: CardSnapshot[]
  authorityName?: string
  authorityCount?: number
  authorityCards?: CardSnapshot[]
  buquWounds?: CardSnapshot[]
  chunlaoCount?: number
  chunlaoCards?: CardSnapshot[]
}

export interface PromptChoice {
  id: { value: string }
  description: string
  label: string
  cards: number[]
  targets: number[]
  parameters: Record<string, string>
  contentIds: string[]
}

export interface PendingDecision {
  kind: string
  playerSeat: number
  prompt: string
  validCardIds: number[]
  validTargetSeats: number[]
  validContentIds: string[]
  sourceSeat: number | null
  incomingCard: string | null
  promptId: { value: number }
  revision: number
  participantFrameId?: number
  isPrivate?: boolean
  requiredCardCount: number
  minimumCardCount?: number
  choices: PromptChoice[]
  targetSeat: number | null
  requiredCardKind: string | null
  skillPrompt?: { skillId: string; name: string; title: string; instructions: string }
  deckReorder?: {
    frameId?: number
    cards: CardSnapshot[]
    topCardIds: number[]
    bottomCardIds: number[]
    choosingBottom: boolean
    requiredTopCount: number | null
    bottomOnly?: boolean
  }
}

export interface GameSnapshot {
  seed?: number | null
  humanSeat: number
  status: string
  winner: string
  turnNumber: number
  currentSeat: number
  phase: string
  drawPileCount: number
  discardPileCount: number
  players: PlayerSnapshot[]
  pendingDecision: PendingDecision | null
  processingCardCount: number
  revision: number
  tableOrder?: number[]
  identityComposition?: { lords: number; loyalists: number; rebels: number; renegades: number }
  publicRevealedCards: CardSnapshot[]
  harvestPickerSeat?: number
  privateRevealedCards?: CardSnapshot[]
  winnerSeat?: number
}

// Fixed combinations are represented by a single opaque action ID. Only
// additional inputs in cardIds / targetSeats may travel back with that ID.
export interface LanAction {
  id: string
  kind: string
  label: string
  fixedCardIds: number[]
  fixedTargetSeats: number[]
  targetCardId?: number
  playedCardKind?: string
  skillId?: string
  equipmentKind?: string
  general?: GeneralChoice
  isDecline?: boolean
  minCards: number
  maxCards: number
  minTargets: number
  maxTargets: number
  cardIds: number[] | null
  targetSeats: number[] | null
  selectedCardCountMatchesTargets?: boolean
  selectableCardTargets?: { cardId: number; targetSeat: number }[]
  selectableCardGroupTargets?: { cardIds: number[]; targetSeat: number }[]
  selectableTargetSequences?: number[][]
  selectedCardsSameSuit?: boolean
  selectedCardsDistinctSuits?: boolean
  selectableCardSuitOverrides?: Record<number, Suit>
  selectedCardsSameNameOrAllEquipment?: boolean
  selectableEquipmentCardIds?: number[]
}

export interface BattleCue {
  sequence: number
  revision: number
  kind: string
  sourceSeat: number
  targetSeats: number[]
  label: string
  actorName: string
  nature: string
  cardKind?: string
  publicCard?: CardSnapshot
  skillId?: string
  hpDelta?: number
  remainingHp?: number
  maximumHp?: number
  drawCount?: number
  originSeat?: number
}
