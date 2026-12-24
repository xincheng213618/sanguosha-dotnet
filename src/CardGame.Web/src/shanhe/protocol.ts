import type { GeneralChoice, RoomInput, RoomView, ShanheTactic, Suit } from '../game/protocol'

export interface Edition {
  id: string
  name: string
  description: string
  source: boolean
}
export interface Selection { edition: string; difficulty: number }
export interface Tier { sourceId: number; groupName: string; name: string; description: string }
export interface CodexNode {
  id: number
  layer: number
  lane: number
  cost: number
  parents: number[]
  conditions: number[]
  name: string
  description: string
  rarity: number
  rewardType: string
  key: string
  runtimeId: string | null
  cardKind: string | null
  icon: number | null
}
export interface Setup {
  editions: Edition[]
  tiers: Tier[]
  generals: GeneralChoice[]
  completionBooks?: number
  maximumRunRecords?: number
  icons: Record<string, number>
  slotRarities: number[]
  tasks: {
    stage: number; sourceId: number; name: string; description: string; requiredCount: number
    bookReward: number; minimumSourceDifficultyId: number; requiresScore: boolean
  }[]
  codex: CodexNode[]
}
export interface Available {
  startingGold: number
  extraSkillSlots: number
  introText?: string
  nodes: number[]
  tactics: ShanheTactic[]
  cards?: (StartingCard & { deckCount: number; reward: boolean; shop: boolean })[]
}
export interface Codex {
  books: number
  unlockedRewardIds: string[]
  equippedTacticIds: (string | null)[]
  loadoutPlans: { id: string; name: string; equippedTacticIds: (string | null)[] }[]
  selectedLoadoutPlanId: string
  runRecords: {
    expeditionKey: string; campaignName: string; playerGeneralName: string; difficulty: number
    won: boolean; booksEarned: number; completedNodes: number; battles: number; completedAtUtc: string
    endingText: string; sourceDifficultyId?: number
  }[]
  tasks: { sourceId: number; completed: number; claimed: boolean }[]
}

export interface Landmark {
  cityId: number; name: string; image: string
  x: number; y: number; width: number; height: number
}
export interface MapNode {
  id: string
  name: string
  description: string
  kind: 'Battle' | 'EliteBattle' | 'BossBattle' | 'Event' | 'Camp' | 'Shop'
  nextNodeIds: string[]
  chapterRole: string
  chapterNumber: number
  requiredChapterProgress: number
  chapterProgressStep: number
  extraChapterBattleIndex: number
  mainline: boolean
  available: boolean
  landmark: Landmark | null
}
export interface Combatant {
  general: GeneralChoice
  boss: boolean
  maxHpBonus: number
  hp: number | null
  initialHandBonus: number
  drawBonus: number
  slashBonus: number
  initialArmor: number
  extraDamage: number
  skills: { name: string; description: string }[]
  armorRecoveryPerRound: number
  armorRecoveryCap: number
  equipment: string[] | null
  openingHandSize?: number
  startingHand?: string[] | null
  startingCards?: string[] | null
}
export interface Formation {
  attemptNumber: number; enemies: Combatant[]; allies: Combatant[]; terrain: string | null
  terrainRule: string | null
  initiative?: string
  verifiedRoles?: boolean
  encounterName?: string
  victoryGold?: number
  healAfterVictory?: number
  rewardHints?: string[]
  transition: {
    general: GeneralChoice; maxHp: number; hp: number; drawCards: number; enemyIndex: number
    equipment: string[] | null; combatant?: Combatant | null
  } | null
}
export interface Encounter {
  formation: Formation; name: string; story: string; victoryGold: number; healAfterVictory: number
  rewardHints: string[]
}
export interface StartingCard { kind: string; suit: Suit; rank: number }
export interface Reward {
  id: string; name: string; description: string; rarity?: number
  gold: number; heal: number; skillId: string | null; tacticSkillId: string | null
  campaignEconomy?: { battleSkillId?: string | null } | null
  bonuses?: Expedition['bonuses'] | null
  startingCards: StartingCard[] | null; startingEquipment: StartingCard[] | null
  addSkillSlots: number
  schoolMembership?: { sourceId: number; schoolId: number; rarity: number }
}
export interface Purchase {
  choiceId: string; name: string; description: string; goldCost: number; hpCost: number
  reward: Reward | null; state: string; canPurchase: boolean; requiresSkillReplacement: boolean
  replaceableSkillIds: string[]
}
export type Category = 'Tactic' | 'Skill' | 'Card' | 'Supply'
export interface Expedition {
  edition: string
  campaignId: string
  campaignName: string
  phase: 'Map' | 'Battle' | 'Reward' | 'NodeChoice' | 'Won' | 'Lost' | 'OpeningSkillDraft'
  currentNodeId: string | null
  playerGeneralId: string
  playerName: string
  currentName: string | null
  currentKind: MapNode['kind'] | null
  difficulty: number
  sourceDifficultyId: number | null
  playerRank: number
  rebirthUsed: boolean
  completedNodeIds: string[]
  battles: number
  chapterNumber: number
  chapterTitle: string | null
  chapterProgress: number
  chapterProgressTarget: number
  activeChapterRouteId: string | null
  storyText: string
  endingText: string
  currentStoryEventName: string | null
  background: string | null
  nodes: MapNode[]
  rewardCategories: Category[]
  rewardOffers: Reward[]
  openingSkillOffers: Reward[]
  bossRewardSummary: {
    title: string; fixedGold: number; skillSlots: number; canConfirm: boolean; isBonusOnly?: boolean
    groups: {
      id: string; name: string; offers: Reward[]; selectedReward: Reward | null
      isSkipped: boolean; skipGold: number; canSkip: boolean; isResolved: boolean
    }[]
  } | null
  rewardSkipGold: number
  canSkipReward: boolean
  nodeChoices: {
    id: string; name: string; description: string; goldCost: number; hpCost: number
    rewardId: string | null; leavesNode: boolean; battleNodeId?: string; companion?: string; reward: Reward | null
    companionInfo?: GeneralChoice | null
  }[]
  pending: Formation | null
  companions: (GeneralChoice & { source?: string; story?: string | null })[]
  completionBooks: number
  hp: number
  maxHp: number
  gold: number
  bonuses: { maxHp: number; initialHand: number; draw: number; slash: number }
  extraSkillSlots: number
  lockedSkillSlots?: number
  startingCards: StartingCard[]
  startingEquipment: StartingCard[]
  extraSkills: { id: string; name: string; description: string }[]
  tactics: Reward[]
  schools: {
    school: { id: number; name: string; description: string; requirements: number[] }
    ownedCounts: number[]; isComplete: boolean
  }[]
  hasPersistentMarket: boolean
  isChapterMarketUnlocked: boolean
  liveMarket: boolean
  liveSchools?: boolean
  buying: boolean
  shopItems: Purchase[]
  shopRefreshCost: number
  shopPaidRefreshRemaining: number
  shopFreeRefreshRemaining: number
  shopPaidRefreshUnlimited: boolean
  shopRestockOnPurchase: boolean
}

export interface JourneyView {
  version: string
  hasSave: boolean
  hasCodex: boolean
  savedAt: string | null
  saveIssue: string | null
  codexIssue: string | null
  settlementPending: boolean
  battleWarning: string | null
  profile: Codex
  run: Expedition | null
  battle: RoomView | null
}
export type Operation =
  | 'start' | 'resume' | 'settle' | 'unlock' | 'equip' | 'remove'
  | 'plan-select' | 'plan-create' | 'plan-rename' | 'plan-delete'
  | 'begin' | 'save' | 'dismiss' | 'retreat' | 'input' | 'bot' | 'buy' | 'refresh'
  | 'move' | 'choice' | 'reward' | 'category' | 'opening' | 'boss' | 'confirm' | 'skip' | 'end'
export interface Command extends Partial<Selection> {
  operation: Operation
  id?: string
  group?: string
  replace?: string
  rank?: number
  slot?: number
  name?: string
  copy?: boolean
  overwrite?: boolean
  input?: RoomInput
}
export type Act = (command: Command) => Promise<JourneyView | undefined>
export type SaveKind = 'campaign' | 'codex'
export type Overlay = 'market' | 'build' | 'end' | 'retreat' | 'files' | 'atlas' | null
