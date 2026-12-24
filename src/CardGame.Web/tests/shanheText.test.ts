import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { rewardText } from '../src/shanhe/rewardText.ts'

test('战法和商品只展示效果，清理紧跟数值、括号或标点的目录附注', () => {
  assert.equal(rewardText(null), '')
  assert.equal(rewardText('初始手牌-2，摸牌数+3不占额外技能槽，本次征程限获得一份。'), '初始手牌-2，摸牌数+3。')
  assert.equal(rewardText('史诗战法：每轮首张杀伤害+1。不占额外技能槽，本版每次征程限获得一份。'), '每轮首张杀伤害+1。')
  assert.equal(rewardText('2026稀有战法：你摸一张牌。不占技能槽。本次征程限获得一次。'), '你摸一张牌。')
  assert.equal(rewardText('当你造成伤害后摸牌。不占技能槽，本次征程限获得一份；铁索逐段判断。'), '当你造成伤害后摸牌。铁索逐段判断。')
  assert.equal(rewardText('多摸X张牌。（X为全场势力数）占用一个额外技能槽。'), '多摸X张牌。（X为全场势力数）')
  assert.equal(rewardText('摸牌阶段多摸一张；占用额外技能槽。'), '摸牌阶段多摸一张。')
  assert.equal(rewardText('2026队友战法：可重复叠加，不占技能槽。'), '可重复叠加。')
  assert.equal(rewardText('今后每场战斗的初始手牌+1。本地战法。'), '今后每场战斗的初始手牌+1。')
  assert.equal(rewardText('2026战法：可重复获得，各份独立结算。不占额外技能槽；品级未核，商店定价为本地编排。'), '可重复获得，各份独立结算。')
  assert.equal(rewardText('当前S5配置普通战法：首张杀伤害+1，不占技能槽。本次征程限获得一份。'), '首张杀伤害+1。')
  assert.equal(rewardText('每回合限一次。\r\n来源说明：目录\r\n仅在出牌阶段生效。'), '每回合限一次。\n仅在出牌阶段生效。')
})

test('真实的每回合限制、成长、叠加和技能栏条件原样保留', () => {
  for (const rule of ['本次征程仅触发一次，获得的技能占用额外技能槽。', '每有一个已解锁的空技能槽，出杀次数+2。',
    '获得的技能占用一个额外技能槽。', '队友摸牌数+1。可重复叠加。', '出牌阶段限一次，重铸一张牌。', '每场战斗开始时装备；同槽新装备替换已有开场装备。'])
    assert.equal(rewardText(rule), rule)
})
