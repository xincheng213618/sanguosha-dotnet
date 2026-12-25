import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { harvestAction, harvestLayout, harvestSnapshot } from '../src/game/harvest.ts'
import { projectDecision } from '../src/game/decision.ts'
import { describe, impact, type VisibleTable } from '../src/game/visible.ts'
import type { BattleCue } from '../src/game/protocol.ts'
import { action, card, player, room } from './fixtures.ts'

const faces = [card(42, 'Slash', 'Heart'), card(41, 'Slash'), card(43, 'Peach')]
const open: BattleCue = {
  sequence: 5, revision: 12, kind: 'PublicReveal', label:'五谷丰登', actorName:'', nature:'Normal',
  sourceSeat:-1, targetSeats:[], harvest:{stage:'Open', key:5, cards:faces},
}
const pick: BattleCue = {...open, sequence:6, kind:'CardTransfer', targetSeats:[1], label:'获得【杀】',
  harvest:{stage:'Pick', key:5, slot:1}}
const close: BattleCue = {...open, sequence:7, harvest:{stage:'Close', key:5}}

test('五谷按公开时间线亮牌和取牌，保留原位和归属，不把牌加入他人的私有手牌列表', () => {
  const initial: VisibleTable = {players:[player(0),player(1)], viewer:0, current:1, log:[]}
  const showing = impact(initial, open)
  assert.deepEqual(showing.harvest?.slots.map(s => s.card.id), [42,41,43])
  assert.equal(showing.harvest?.pickup, undefined)
  const taken = impact(showing, pick)
  assert.deepEqual(taken.harvest?.slots.map(s => s.takenBy), [undefined,1,undefined])
  assert.equal(showing.harvest?.slots[1].takenBy, undefined)
  assert.equal(taken.players[1].handCount, 5)
  assert.equal(describe(pick, taken.players), '甲 从五谷丰登获得【杀】')
  assert.equal(impact(taken, pick).players[1].handCount, 5)
  assert.equal(impact(taken, {...pick, sequence:7, harvest:{stage:'Pick', key:5, slot:99}}).harvest, taken.harvest)
  assert.deepEqual(taken.players[1].hand, [])
  assert.equal(taken.lastCard, undefined)
  const own = impact(taken, {...pick, sequence:7, targetSeats:[0], harvest:{stage:'Pick', key:5, slot:2}})
  assert.equal(own.players[0].hand.at(-1)?.id, faces[2].id)
  assert.equal(own.players[0].handCount, 5)
  assert.equal(taken.players[0].handCount, 4)
  assert.equal(impact(taken, close).harvest, undefined)
  const again = impact(taken, {...open, sequence:8, harvest:{stage:'Open', key:8, cards:[faces[1]]}})
  assert.equal(impact(again, close).harvest?.key, 8)
  assert.deepEqual(again.harvest?.slots, [{card:faces[1]}])
})

test('本人一次点牌使用已发布的唯一操作，重连保留已取的牌，旧版服务器也可选', () => {
  const view = room([action('opaque-red','Choice',[42]),action('opaque-peach','Choice',[43])], 'SelectHarvestCard')
  const game = view.game!
  game.harvestPickerSeat = 0
  game.pendingDecision!.validCardIds = [42,43]
  game.publicRevealedCards = [faces[0],faces[2],card(101,'Dodge')]
  const pool = harvestSnapshot(game, [open,pick])!
  assert.equal(pool.picker, 0)
  assert.equal(pool.pickup, undefined)
  assert.equal(pool.slots[1].takenBy, 1)
  const d = projectDecision(view)
  const choose = (slot:number) => harvestAction(pool.slots[slot], pool.picker, view.viewerSeat,
    d.state.prompt, d.state.actions)
  assert.equal(choose(1), undefined)
  assert.equal(choose(0), 'opaque-red')
  const input = projectDecision(view, d.selectAction(choose(0)!)).input()!
  assert.equal(input.actionId, 'opaque-red')
  assert.equal(input.expectedRevision, game.revision)
  assert.equal(input.promptId, game.pendingDecision!.promptId.value)
  assert.deepEqual(input.cardIds, [])
  assert.equal(harvestAction(pool.slots[0], 0, 1, d.state.prompt, d.state.actions), undefined)
  assert.equal(harvestAction(pool.slots[0], 0, 0, d.state.prompt, [...d.state.actions, view.actions[0]]), undefined)
  const stale = {...game.pendingDecision!,validCardIds:[43]}
  assert.equal(harvestAction(pool.slots[0], 0, 0, stale, d.state.actions), undefined)
  assert.equal(harvestAction(pool.slots[2], 0, 0, stale, d.state.actions), 'opaque-peach')
  delete game.harvestPickerSeat
  assert.deepEqual(harvestSnapshot(game, [])?.slots.map(s => s.card.id), [42,43])
})

test('非本人回合和结算无懈时只显示公开选牌，不把其他亮牌当成五谷', () => {
  const game = room([], 'Nullification').game!
  game.harvestPickerSeat = 1
  game.publicRevealedCards = [...faces, card(202,'Alcohol')]
  const pool = harvestSnapshot(game, [open])!
  assert.equal(pool.picker, 1)
  assert.deepEqual(pool.slots.map(s => s.card.id), [42,41,43])
  assert.equal(harvestAction(pool.slots[0], 1, 0, game.pendingDecision, []), undefined)
  assert.equal(harvestSnapshot({...game, harvestPickerSeat:null}, [open,pick,close]), undefined)
})

test('五谷窄屏可横滑且牌面可触控，宽屏两行容纳整组牌', () => {
  const phone = harvestLayout(252, 65, 8)
  assert.equal(phone.columns, 8)
  assert.ok(phone.width >= 44 && phone.width * 1.4 <= 65)
  const table = harvestLayout(435, 280, 8)
  assert.equal(table.columns, 4)
  assert.ok(table.width * 4 + 18 <= 435 && table.width * 2.8 + 6 <= 280)
  assert.equal(harvestLayout(895,320,8).columns, 8)
  const large = harvestLayout(1040,430,8,172)
  assert.equal(large.columns, 4)
  assert.ok(large.width > 126 && large.width * 2.8 + 6 <= 430)
  assert.deepEqual(harvestLayout(400,530,2,126), {columns:2, width:126})
})
