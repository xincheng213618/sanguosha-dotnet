// Some campaign descriptions have catalog notes appended directly to the rule,
// even without a separator. Only remove the stock phrases in the display copy.
export function rewardText(description?: string | null) {
  return (description ?? '').split(/\r?\n/)
    .map(line => line.trim())
    .filter(line => !/^(?:来源|来源说明|实现说明|验证说明|兼容说明|本地约定)：/.test(line))
    .join('\n').trim()
    .replace(/^(?:当前S5配置|2026)?(?:普通|稀有|史诗|传说|队友)?战法：\s*/, '')
    .replace(/本地战法。$/, '')
    .replace(/；品级未核，商店定价为本地编排。$/, '。')
    .replace(/(?:不占(?:额外)?技能槽[，。])?本(?:次|版每次)征程限获得(?:一份|一次)(?:[。；]|$)/g, '。')
    .replace(/不占(?:额外)?技能槽。$/g, '。')
    .replace(/(^|[。；）】！？”])占用(?:一个)?额外技能槽。(?=$|\n)/g, '$1')
    .replace(/每场战斗开始时装备。(?=每场战斗开始时置入装备区)/g, '')
    .replace(/[，；。]+。/g, '。').replace(/^。/, '').replace(/；$/, '。').trim()
}
