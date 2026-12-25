// The JSON contract of CardGame.Lan. Numeric seats are zero-based and card IDs
// identify individual physical cards. All player data belongs to this viewer.

export interface LanMode {
  id: string
  name: string
  playerCount: number
  deckId?: string
  category: 'identity' | 'team' | 'national' | 'activity' | 'wushuang'
  groupId: string
  groupName: string
  description: string
  multiplayer: boolean
  humanSeatSlots?: number[] | null
  deckChoices?: ModeChoice[]
  teamChoices?: ModeChoice[]
  guanduRoleChoices?: ModeChoice[]
  aspirationRanks?: number[]
  difficulty?: number
}

export interface ModeChoice { id: string; name: string }

export type RoomPhase = 'Waiting' | 'Playing' | 'Completed' | 'Faulted'
export type RoomSeatKind = 'Empty' | 'Human' | 'Ai'

export interface RoomSeat {
  seat: number
  kind: RoomSeatKind
  name: string
  ready: boolean
  isHost: boolean
  canRelease?: boolean
  fixedAi?: boolean
}

export interface RoomSummary {
  id: string
  name: string
  modeId: string
  modeName: string
  deckId?: string | null
  capacity: number
  humans: number
  ai: number
  phase: RoomPhase
  teamNames?: Record<string, string>
  humanTeamId?: string | null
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
  /** Publicly observed faces only, without physical IDs or hand positions. */
  publicHands?: Record<number, ObservedCard[]>
  printedFactions?: Record<string, string>
  quickIdentity?: CreateRoomRequest
  summary?: import('../history').HistoryEntry | null
  clockRunning?: boolean
  decisionClock?: {
    windowId: number
    seat: number | null
    remainingMilliseconds: number
    durationMilliseconds: number
    delayMilliseconds: number
  } | null
  shopRemainingMilliseconds?: number
  nian?: { remainingMilliseconds: number; sharedRevives: number; remainingRevives: number }
  stageText?: string
  wushuangTactics?: { id: number; name: string; description: string; quality: number }[]
  skillProgress?: { contentId: string; progressText: string; stateText: string; description: string }[]
  handGuidance?: { cardId:number; canPlay:boolean; reason:string; message:string }[]
}

export interface CreateRoomRequest {
  name: string
  playerName: string
  modeId: string
  protocolVersion?: number
  deckId?: string
  humanRole?: 'Lord' | 'Loyalist' | 'Rebel' | 'Renegade'
  humanTeamId?: string
  humanGuanduRole?: string
  wenheAspirationRank?: number
  confirmOpeningHand?: boolean
  manualDiscard?: boolean
  useCustomGenerals?: boolean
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
  targetHandSlot?: number
}

export type Suit = 'Spade' | 'Heart' | 'Club' | 'Diamond' | 'None'
export type Role = 'Lord' | 'Loyalist' | 'Rebel' | 'Renegade' | 'TeamA' | 'TeamB' | 'Contestant'

export type ObservedCard = Pick<CardSnapshot,'kind' | 'suit' | 'displayName'> & Partial<Pick<CardSnapshot,'rank' | 'rankText'>>

export interface CardSnapshot {
  id: number
  kind: string
  suit: Suit
  rank: number
  displayName: string
  rankText: string
  occupiedEquipmentSlot?: string
  qinJudgmentSlot?: string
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
  relatedSkills?: { id:string; name:string; description:string }[]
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
  rosterCategory?: string
  variant?: string | null
  portraitKey?: string | null
  characterId?: string | null
  factionId?: string | null
  baseHp: number
  skills: GeneralSkill[]
}

export interface ShanheTactic {
  id: string
  skillId?: string
  name: string
  description: string
  icon?: string
  rarity?: number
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
  secondaryGeneralId?: string
  secondaryGeneralName?: string
  secondaryPortraitKey?: string
  isSecondaryGeneralPublic?: boolean
  secondarySkills?: GeneralSkill[]
  teamId?: string
  isTeamRevealed?: boolean
  survivalRank?: number
  wenheChampionMarkUsed?: boolean
  wushuangTacticIds?: number[]
  wushuangExtraSkillIds?: string[]
  wushuangFreeSkillSlots?: number
  shanheTactics?: ShanheTactic[]
  hp: number
  maxHp: number
  isAlive: boolean
  isResting?: boolean
  isGeneralPublic: boolean
  identityConcealed?: boolean
  hasAlcoholEffect: boolean
  alcoholDamageBonus?: number
  isChained: boolean
  isFaceDown?: boolean
  armor?: number
  incomingDamageCap?: number
  hpUndefined?: boolean
  happyQiaoHealth?: { daQiaoHp: number; xiaoQiaoHp: number; maximumHp: number }
  handCount: number
  handLimit?: number
  slashCount?: number
  slashLimit?: number
  viewerCanUseHand?: boolean
  hand: CardSnapshot[]
  equipment: CardSnapshot[]
  isEquipmentAreaAbolished?: boolean
  equipmentSlotCapacities?: Record<string, number>
  judgment: CardSnapshot[]
  isJudgmentAreaAbolished?: boolean
  mouCaoPiControls?: { kind: 'BasicHandOnly' | 'TrickHandOnly' | 'EquipmentHandOnly' | 'SkillsInvalid' | 'CannotRespond' }[]
  issuedPlayPhaseUseProhibitions?: { actorSeat: number }[]
  issuedPlayPhaseSuitUseAllowances?: { suits: Suit[]; expiry?: string }[]
  beneficiarySuitShields?: { suit: Suit }[]
  deferredHandAlignments?: { source: { ownerSeat: number }; dueKind: string }[]
  turnHandCategoryRestrictions?: { category: 'Basic' | 'Trick' | 'Equipment' | 'InstantTrick'; turnNumber: number; turnSeat: number }[]
  sourceCurses?: { sourceSeat: number; actualDrawCount: number; card: CardSnapshot }[]
  factionId?: string
  isFactionRevealed?: boolean
  skills?: GeneralSkill[]
  skillRuntimeStates?: {
    skillId: string; isAcquired: boolean; polarity: string | null
    usages: { usageId: string; scope: string; count: number }[]
  }[]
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
  publicDeferredPileName?: string
  publicDeferredPileCards?: CardSnapshot[]
  publicDeferredPileCount?: number
  publicPersistentPileName?: string
  publicPersistentPileCards?: CardSnapshot[]
  publicPersistentPileCount?: number
  publicPersistentPiles?: { name: string | null; sourceSkillId: string; cards: CardSnapshot[]; count: number }[]
  pojunHoldCards?: CardSnapshot[]
  pojunHoldCount?: number
  roundHoldCount?: number
  namedAmbushPiles?: {
    skillId: string; pileName: string; count: number
    entries: { card: CardSnapshot; recordedKind: string }[] | null
  }[]
  privateWhirlPiles?: { skillId: string; pileName: string; count: number; cards?: CardSnapshot[] }[]
  privateTurnHolds?: { holdId: number; skillId: string; expiresTurnNumber: number; count: number; cards?: CardSnapshot[] }[]
  privateGeneralLibraries?: {
    source: { ownerSeat: number; capabilitySkillId: string }
    count: number
    revealedGeneralId?: string | null
    generalIds?: string[]
    declaredSkillId?: string
    gender?: string
    factionId?: string
  }[]
  originalHandEntities?: { skillId: string; stateId: string; name: string; remainingCount: number; cardIds: number[] | null }[]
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
  targetHandChanged?: boolean
  requiredCardCount: number
  minimumCardCount?: number
  choices: PromptChoice[]
  targetSeat: number | null
  requiredCardKind: string | null
  skillPrompt?: { skillId: string; name: string; title: string; instructions: string }
  forcedHandSelection?: { skillId: string; lockId: number; phaseToken: number; cardId: number; remainingUses: number }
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
  modeKind?: 'Identity' | 'Team' | 'NationalWarLite' | 'Survival'
  identityComposition?: { lords: number; loyalists: number; rebels: number; renegades: number }
  publicRevealedCards: CardSnapshot[]
  benevolenceCards?: CardSnapshot[]
  cardDeclarations?: {
    declarationId: number; ownerSeat: number; actorSeat: number; declaredKind: string
    targetSeats: number[]; isRevealed: boolean; revealedCard?: CardSnapshot; ownerCost?: CardSnapshot
  }[]
  harvestPickerSeat?: number | null
  privateRevealedCards?: CardSnapshot[]
  friendPredictions?: { ownerSeat: number; predictionId: number; values: string[]; index: number; correct: number; revealed: boolean }[]
  turnProhibitedPhysicalCards?: { recipientSeat: number; turnNumber: number; turnSeat: number; cardIds: number[] }[]
  winnerSeat?: number
  winnerTeamId?: string
  winnerFactionId?: string
  dragonBoatDraft?: { teammateSeat: number; generalIds: string[] }
  dragonBoatStandings?: { teamId: string; treasures: number; rank: number; reachedSequence: number; tangZiVictory: boolean }[]
  guanduActivity?: {
    event: string; roundNumber: number; playerCommanderSeat: number; opponentCommanderSeat: number
    deckExhausted: boolean; playerTeamId: string; humanRole: 'General' | 'Commander'; layoutIndex: number
  }
  wenheRule?: { roundNumber: number; rule: string }
  wenheAspiration?: { goalRank: number; canUseChampionMark: boolean; championMarkUsed: boolean }
  wushuang?: WushuangSnapshot
}

export interface WushuangShopOffer {
  id: string
  name: string
  description: string
  cost: number
  skillId: string | null
  kind: 'Skill' | 'Draw' | 'Recover' | 'MaxHp' | 'Tactic' | 'Card'
  requiredLevel: number
  quality: number
  tacticId: number | null
  cardKind: string | null
  cardOfferId?: number
  cardSuit?: Suit | null
  cardRank?: number | null
}

export interface WushuangSnapshot {
  seat: number
  level: number
  experience: number
  experienceToNextLevel: number
  tokens: number
  extraSkillIds: string[]
  offers: WushuangShopOffer[]
  canShop: boolean
  canPreview?: boolean
  waitingForShop?: boolean
  rerollCost: number
  levelUpCost: number
  remainingMilliseconds: number
  revision: number
  firstNormalSeat: number
  roundNumber?: number
  extraSkillCapacity: number
  freeRerolls: number
  replaceableOriginalSkillIds: string[]
  phase: 'Closed' | 'OpeningTactic' | 'Shopping'
  windowId: number
  remainingTurns?: number
  isLocked: boolean
  purchasedOffers: WushuangShopOffer[]
  tacticIds: number[]
}

// Fixed combinations are represented by a single opaque action ID. Only
// additional costs, targets or a zero-based hidden hand slot travel back with it.
export interface LanAction {
  id: string
  kind: string
  label: string
  fixedCardIds: number[]
  fixedTargetSeats: number[]
  recommendedCardIds?: number[]
  targetCardId?: number
  deferTargetHand?: boolean
  playedCardKind?: string
  skillId?: string
  equipmentKind?: string
  general?: GeneralChoice
  generalSlot?: 'Primary' | 'Secondary'
  fullRoster?: boolean
  offerId?: string
  replaceSkillId?: string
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
  counters?: Pick<PlayerSnapshot,'handCount'|'handLimit'|'slashCount'|'slashLimit'>
  sequence: number
  revision: number
  kind: string
  sourceSeat: number
  targetSeats: number[]
  targetNames?: string[]
  label: string
  actorName: string
  nature: string
  cardKind?: string
  publicCard?: CardSnapshot
  originZone?: 'Hand' | 'Equipment' | 'Judgment'
  publicCardId?: number
  harvest?: { stage: 'Open' | 'Pick' | 'Close'; key: number; cards?: CardSnapshot[]; slot?: number }
  judgmentStage?: 'Requested' | 'Replaced' | 'Resolved'
  judgmentTitle?: string
  judgmentOutcome?: string
  isChained?: boolean
  isFaceDown?: boolean
  duelOpponentSeat?: number
  effectCardKind?: string
  effectNullified?: boolean
  chainDepth?: number
  fireAttackPayment?: 'Discard' | 'Reveal' | 'ColorDiscard' | 'None'
  revealedSuit?: Suit
  skillId?: string
  hpDelta?: number
  remainingHp?: number
  maximumHp?: number
  drawCount?: number
  originSeat?: number
}
