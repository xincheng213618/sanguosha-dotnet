import { request, type CardText } from './transport'
import { artworkChanged, originalPortrait } from './portraitSheets'
import type { BattleCue } from './game/protocol'

type Skin = { id: string; name: string; url: string }
type Artwork = { portraits: Record<string, Skin[]>; aliases: Record<string, string>; alternates?: Record<string,string> }
export type PrintedCard = CardText & {slot?: string | null; range?: number | null}
declare const __CARD_IMAGES__: string[]
const existing = new Set(typeof __CARD_IMAGES__ === 'undefined' ? [] : __CARD_IMAGES__)
let index: Artwork = { portraits:{}, aliases:{} }
let hasPortraitIndex = false
let portraitLoad: Promise<void> | undefined
export const cardIndex = new Map<string, PrintedCard>()

// A view-as play keeps the physical card's suit and rank, but its name
// must match the effective illustration on both the flight and the table.
export function playedCardName({publicCard, cardKind, label}: BattleCue) {
  if (publicCard && (!cardKind || publicCard.kind === cardKind)) return publicCard.displayName
  return cardKind ? cardIndex.get(cardKind)?.displayName ?? label : undefined
}

// These read-only catalogs can arrive independently, including after reconnect.
// Neither is a prerequisite for authenticating a seat or making a decision.
async function loadCatalog<T>(path:string, apply:(data:T)=>void, delay=1000):Promise<void> {
  try {
    apply(await request<T>(path))
  } catch {
    if (typeof window !== 'undefined')
      window.setTimeout(() => void loadCatalog(path, apply, Math.min(30000,delay*2)),delay)
    return
  }
  artworkChanged()
}

export async function loadArtwork() {
  portraitLoad = loadCatalog<Artwork>('artwork',value => { index = value; hasPortraitIndex = true })
  await Promise.all([
    portraitLoad,
    loadCatalog<PrintedCard[]>('card-index',list => list.forEach(card => cardIndex.set(card.kind,card))),
  ])
}

// Importing a skin list is the one operation that must wait for the catalog.
// Treat a failed load as unavailable, never as an empty replacement list.
export async function requirePortraitIndex() {
  await portraitLoad
  if (!hasPortraitIndex) throw new Error('武将皮肤列表尚未加载，请稍后重试。原设置已保留。')
}

export function artKey(id: string) {
  const key = id.replace(/^(?:standard:|classic:|national:(?:wei-|shu-|ambitious-)?)/,'')
    .replace(/^(mou|boundary|sp|ol|friend|magic|mobile|anniversary|happy|le|wumiao):/,'$1-')
  return Object.hasOwn(index.aliases, key) ? index.aliases[key] : key
}

export function skins(id: string) {
  const key = artKey(id)
  if (Object.hasOwn(index.portraits,key) && index.portraits[key].length) return index.portraits[key]
  const mapped = index.alternates?.[key]
  if (mapped && index.portraits[mapped]?.length) return index.portraits[mapped]
  const original = originalPortrait(key) ?? (mapped && originalPortrait(mapped))
  return original ? [{ id:'ink',name:'原创立绘',url: original }] : []
}

// The gallery, battle portrait and clothes button must agree on the edition
// and the saved choice, even when a custom general borrows a portrait.
export function skinChoice(id: string, selected?: Record<string, string>, alternate?: string | null) {
  const own = skins(id)
  const fallback = !own.length && alternate ? alternate.replaceAll('_','-') : null
  const list = fallback ? skins(fallback) : own
  const key = artKey(fallback ?? id)
  const choice = selected?.[id] ?? selected?.[key] ?? (alternate && selected?.[alternate])
  const saved = choice ? Math.max(0,list.findIndex(s => s.id === choice)) : 0
  return { list, key, saved }
}

export function portrait(id: string, selected?: Record<string, string>, alternate?: string | null) {
  const {list,saved} = skinChoice(id,selected,alternate)
  return list[saved]?.url ??
    (hasPortraitIndex ? '/art/lobby-featured-general.png' : '/art/lobby-river-city.png')
}

// Atlas order matches the original illustration sheets. CardKind remains the rules identity.
export const sheets = [
  ['QiBaoDao','BaiBiDao','ZhanhunDao','ColdSlash','AnqiFeiren','YaodaoChitong','Leizhen','DagongChe','ShanRangZhaoShu'],
  ['ZhaoguMirror','HuxinMirror','BintieDoubleHalberd','BlackIronChain','FiveElementsFan','Sanlue','TianjiDiagram','TaigongYinfu','ChiwenPendant'],
  ['RedBloodBlade','GeneralWeapon','Xuanjian','PurpleGoldCrown','RedCottonRobe','LionBelt','NationalStyleRobe','CrimsonSoulZither','QimenEightTrigrams'],
  ['DustlessGoldenSpear','ShuraInfernoHalberd','DelusionCrown','ThunderChariot','OlThunderChariot','Zong','RealgarWine','Intoxication','Poison'],
  ['AllianceFeast','SowBeans','TransplantWood','ReturnSoul','StarShift','BeamSwap','HandRedistribution','WenheChaos','StoreGrain'],
  ['FireSlash','ThunderSlash','SameBoat','StriveUpstream','AgainstCurrent','Reinforcements','UnitedEffort','WumiaoFlood','QizhengXiangsheng'],
]
const tiles = new Map(sheets.flatMap((kinds,page) => kinds.map((kind,i) =>
  [kind, {url:'/cards/ink-' + (page + 1) + '.png', x:i%3, y:Math.floor(i/3)}] as const)))
const shared: Record<string, string> = { ShanheXingtianAxe:'XingtianAxe', OlThunderChariot:'ThunderChariot' }

export function cardTile(kind: string) { return tiles.get(kind) }
export function equipmentArt(kind: string) {
  const file = 'equip-' + (shared[kind] ?? kind)
  return existing.has(file) ? '/art/Cards/' + file + '.png' : undefined
}

export function cardArt(kind: string) {
  const image = shared[kind] ?? kind
  return tiles.get(kind)?.url ?? '/art/Cards/' + (existing.has(image) ? encodeURIComponent(image) : 'GeneralWeapon') + '.png'
}

export { factions } from './game/board'
export const roles: Record<string, string> = { Lord: '主公', Loyalist: '忠臣', Rebel: '反贼', Renegade: '内奸' }
export const rolesInfo: Record<string, string> = {
  Lord: '生存至最后，消灭反贼和内奸。',
  Loyalist: '保护主公，消灭反贼和内奸。',
  Rebel: '击败主公，避免内奸独自存活。',
  Renegade: '先除去其余角色，最后独自击败主公。',
}
export const phases: Record<string, string> = {
  NotStarted: '选将', Draw: '摸牌', Play: '出牌', Discard: '弃牌', Finished: '结束',
}
export const outcomes: Record<string, string> = {
  LordAndLoyalists: '主忠获胜', Rebels: '反贼获胜', Renegade: '内奸获胜', Draw: '平局',
}
export const numerals = '一二三四五六七八'
