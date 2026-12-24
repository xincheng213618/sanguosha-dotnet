type Skin = { id: string; name: string; url: string }
declare const __PORTRAITS__: Record<string, Skin[]>

export function skins(id: string) {
  return __PORTRAITS__[id.replace(/^classic:/, '')] ?? []
}

export function portrait(id: string, selected?: Record<string, string>) {
  const options = skins(id)
  return (options.find(s => s.id === selected?.[id]) ?? options[0])?.url ?? '/art/lobby-featured-general.png'
}

export function cardArt(kind: string) {
  return '/art/Cards/' + encodeURIComponent(kind) + '.png'
}

export const factions: Record<string, string> = { wei: '魏', shu: '蜀', wu: '吴', qun: '群' }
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
