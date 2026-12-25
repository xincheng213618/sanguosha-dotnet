import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { projectDecision, requestId } from '../src/game/decision.ts'
import type { LanAction } from '../src/game/protocol.ts'
import { action, card, room } from './fixtures.ts'

test('a physical card selects only its published targets and does not send extra inputs', () => {
  const view = room([action('a', 'Slash', [1], [1]), action('b', 'Slash', [1], [4]),
    action('c', 'Slash', [3], [2]), action('end', 'EndPlay')])
  const start = projectDecision(view)
  assert.deepEqual(start.state.availableCards, [1, 3])
  assert.deepEqual(start.state.availableTargets, [])
  assert.equal(start.state.endAction?.id, 'end')
  assert.equal(start.input(), null)
  const source = projectDecision(view, start.selectCard(1))
  assert.deepEqual(source.state.availableTargets, [1, 4])
  assert.equal(projectDecision(view, source.selectTarget(2)).input(), null)
  const target = projectDecision(view, source.selectTarget(4))
  const command = target.input()!
  assert.deepEqual(command, { actionId: 'b', expectedRevision: 15, promptId: 11,
    cardIds: [], targetSeats: [], requestId: command.requestId })
  assert.equal(projectDecision(view, target.selectTarget(4)).input(), null)
  assert.equal(projectDecision(view, target.selectTarget(1)).input()?.actionId, 'a')
  const switched = projectDecision(view, target.selectCard(3))
  assert.deepEqual(switched.state.selectedTargets, [2])
  assert.deepEqual(switched.state.availableTargets, [2])
  assert.equal(switched.input()?.actionId, 'c')
  const cancelled = projectDecision(view, switched.selectTarget(2))
  assert.equal(cancelled.input(), null)
  assert.deepEqual(cancelled.state.selectedCards, [3])
  assert.deepEqual(cancelled.state.selectedTargets, [])
  assert.equal(projectDecision(view, cancelled.selectTarget(2)).input()?.actionId, 'c')
  view.room.modeId = 'tutorial'
  assert.deepEqual(projectDecision(view, projectDecision(view).selectCard(3)).state.selectedTargets, [])
})

test('conversion and target equipment ambiguity requires an explicit opaque action', () => {
  const view = room([action('basic', 'Slash', [1], [1]),
    action('hand', 'Dismantlement', [1], [1], { skillId: 'qixi' }),
    action('equip', 'Dismantlement', [1], [1], { skillId: 'qixi', targetCardId: 7 })])
  const target = projectDecision(view, projectDecision(view).selectCard(1))
  assert.deepEqual(target.state.selectedTargets, [1])
  assert.deepEqual(target.state.options, view.actions)
  assert.equal(target.input(), null)
  assert.equal(projectDecision(view, target.selectAction('equip')).input()?.actionId, 'equip')
  assert.equal(projectDecision(view, target.selectAction('equip')).input(0), null)
  const hidden = projectDecision(view, target.selectAction('hand'))
  assert.equal(hidden.state.canConfirm, false)
  assert.equal(hidden.input(), null)
  assert.equal(hidden.input(2)?.targetHandSlot, 2)
  assert.deepEqual(hidden.input(2)?.cardIds, [])
  assert.deepEqual(hidden.input(2)?.targetSeats, [])
  for (const slot of [-1,0.5,4]) assert.equal(hidden.input(slot), null)
})

test('多张材料转成同一张过拆时，先付齐材料再显示目标牌区', () => {
  const view = room([
    action('hand','Dismantlement',[1,3],[1],{skillId:'convert'}),
    action('equipment','Dismantlement',[1,3],[1],{skillId:'convert',targetCardId:7}),
  ])
  const first = projectDecision(view, projectDecision(view).selectCard(1))
  assert.equal(first.state.zonePicker,undefined)
  const complete = projectDecision(view, first.selectCard(3))
  assert.deepEqual(complete.state.zonePicker?.zones.map(z => z.name),['手牌区','装备区'])
  assert.equal(projectDecision(view, complete.selectAction('hand')).input(2)?.targetHandSlot,2)
})

test('a single hidden zone prompts for a back even when no competing target action exists', () => {
  const view = room([action('take','Snatch',[1],[1])])
  const target = projectDecision(view, projectDecision(view).selectCard(1))
  assert.deepEqual(target.state.options, view.actions)
  assert.equal(target.input(), null)
  assert.equal(target.input(0)?.targetHandSlot, 0)
  assert.equal(target.input(3)?.targetHandSlot, 3)
  assert.equal(projectDecision(view, target.selectTarget(1)).input(0), null)
})

test('a single skill choice is preselected without declining or committing it', () => {
  const view = room([action('help','Choice',[],[1]), action('pass','Choice',[],[],{isDecline:true})], 'ProgramTrigger')
  view.game!.pendingDecision!.skillPrompt = {skillId:'gift',name:'赠',title:'赠',instructions:''}
  const initial = projectDecision(view)
  assert.deepEqual(initial.state.selectedTargets,[1])
  assert.equal(initial.input()?.actionId,'help')
  assert.equal(projectDecision(view, initial.selectTarget(1)).input(),null)
  assert.equal(projectDecision(view, initial.blank).input(),null)
  assert.equal(projectDecision(view, initial.selectAction('pass')).input()?.actionId,'pass')
  view.actions.push(action('more','Choice',[],[2]))
  assert.deepEqual(projectDecision(view).state.selectedTargets,[])
})

test('a forced hand selection still exposes a different weapon recast as a separate action', () => {
  const recast = action('recast','Recast',[4])
  const view = room([action('attack','Slash',[1],[1]),recast,action('end','EndPlay')])
  view.room.modeId = 'activity:hulao-2022'
  view.game!.pendingDecision!.forcedHandSelection = {skillId:'lock',lockId:1,phaseToken:3,cardId:1,remainingUses:1}
  const locked = projectDecision(view)
  assert.deepEqual(locked.state.availableCards,[1])
  assert.deepEqual(locked.state.options,[recast])
  assert.equal(locked.input(), null)
  assert.equal(projectDecision(view,locked.selectAction(recast.id)).input()?.actionId,'recast')
  assert.deepEqual(projectDecision(view,locked.blank).state.selectedCards,[1])
})

test('ordered Borrowed Sword targets never reverse, while Fangtian accepts the published set', () => {
  const view = room([action('pair', 'BorrowedSword', [1], [3, 4]), action('fan', 'Slash', [3], [2, 4])])
  const source = projectDecision(view, projectDecision(view).selectCard(1))
  assert.deepEqual(source.state.availableTargets, [3])
  const a = projectDecision(view, source.selectTarget(3))
  assert.equal(a.input(), null)
  const b = projectDecision(view, a.selectTarget(4))
  assert.equal(b.input()?.actionId, 'pair')
  assert.deepEqual(b.selectTarget(3).targets, [])
  const slash = projectDecision(view, b.selectCard(3))
  const second = projectDecision(view, slash.selectTarget(4))
  assert.equal(projectDecision(view, second.selectTarget(2)).input()?.actionId, 'fan')
})

test('cards for self or no target resolve from hand without an extra target click', () => {
  const view = room([action('heal', 'Peach', [2], [0]), action('equip', 'Equip', [4])])
  const source = projectDecision(view)
  assert.equal(projectDecision(view, source.selectCard(2)).input()?.actionId, 'heal')
  assert.equal(projectDecision(view, source.selectCard(4)).input()?.actionId, 'equip')
})

test('military Iron Chain permits recast or one or two targets without leaking additional inputs', () => {
  const view = room([action('recast', 'Recast', [1]), action('one', 'IronChain', [1], [0]),
    action('two', 'IronChain', [1], [1]), action('both', 'IronChain', [1], [0, 1])])
  view.room.modeId = 'identity:lan-military-5'
  view.game!.players[0].hand[0] = card(1, 'IronChain')
  const source = projectDecision(view, projectDecision(view).selectCard(1))
  assert.equal(source.input()?.actionId, 'recast')
  assert.equal(source.state.confirmLabel, '重铸')
  assert.deepEqual(source.state.availableTargets, [0, 1])
  const first = projectDecision(view, source.selectTarget(1))
  assert.equal(first.input()?.actionId, 'two')
  assert.match(first.state.hint, /可再选目标/)
  const second = projectDecision(view, first.selectTarget(0))
  assert.equal(second.input()?.actionId, 'both')
  assert.deepEqual(second.input()?.targetSeats, [])
  assert.equal(projectDecision(view, second.selectTarget(1)).input()?.actionId, 'one')
})

test('responses bind complete pairs, decline and exact choice IDs', () => {
  const view = room([action('pair', 'Choice', [1, 2]), action('take', 'Choice', [], [], { isDecline: true })],
    'RespondSlash')
  const first = projectDecision(view, projectDecision(view).selectCard(2))
  assert.equal(first.input(), null)
  assert.equal(projectDecision(view, first.selectCard(1)).input()?.actionId, 'pair')
  assert.equal(projectDecision(view, first.selectAction('take')).input()?.actionId, 'take')
})

test('丈八响应可使用已授权的木牛牌，付齐两张才绑定借刀目标，换提示不延续选择', () => {
  const view = room([action('choice:pair','Choice',[2,8],[1])],'RespondSlash')
  const me = view.game!.players[0]
  me.equipment = [card(5,'ZhangbaSerpentSpear'),card(6,'WoodenOx')]
  me.woodenOxGrainCount = 1
  me.woodenOxGrain = [card(8,'Peach')]
  const prompt = view.game!.pendingDecision!
  prompt.choices = [{id:{value:'pair'},label:'丈八',description:'丈八',cards:[2,8],targets:[1],contentIds:[],
    parameters:{response:'zhangba-slash',equipment:'ZhangbaSerpentSpear'}}]
  const start = projectDecision(view)
  assert.deepEqual(start.state.availableCards,[])
  const spear = projectDecision(view,start.toggleSpear())
  assert.deepEqual(spear.state.availableCards,[2,8])
  const first = projectDecision(view,spear.selectCard(8))
  assert.deepEqual(first.state.selectedTargets,[])
  assert.equal(first.input(),null)
  const draft = first.selectCard(2)
  const complete = projectDecision(view,draft)
  assert.deepEqual(complete.state.selectedTargets,[1])
  assert.equal(complete.input()?.actionId,'choice:pair')
  assert.deepEqual(complete.input()?.targetSeats,[])
  prompt.promptId.value++
  assert.equal(projectDecision(view,draft).state.spear?.selected,false)
  me.equipment = []
  assert.deepEqual(projectDecision(view).state.availableCards,[2,8])
})

test('only one viewer can answer a private general prompt; revisions invalidate old drafts', () => {
  const view = room([action('general:a', 'SelectGeneral', [], [],
    { general: { id: 'a', name: '甲', baseHp: 4, skills: [] } })], 'SelectGeneral')
  const draft = projectDecision(view).selectAction('general:a')
  assert.equal(projectDecision(view, draft).input()?.actionId, 'general:a')
  assert.equal(projectDecision(view, draft, true).input(), null)
  assert.equal(projectDecision({ ...view, viewerSeat: 1 }, draft).state.prompt, null)
  assert.equal(projectDecision({ ...view, room: { ...view.room, id: 'table-b' } }, draft).input(), null)
  assert.equal(projectDecision({ ...view, version: 16 }, draft).input()?.actionId, 'general:a')
  view.game!.revision++
  assert.equal(projectDecision(view, draft).state.prompt, null)
  view.game!.pendingDecision!.revision++
  assert.equal(projectDecision(view, draft).input(), null)
  assert.equal(projectDecision({ ...view, game: null }, draft).input(), null)
})

test('discard uses extra parameters and honors the exact count', () => {
  const view = room([action('discard', 'DiscardCards', [], [],
    { minCards: 2, maxCards: 2, cardIds: [1, 2, 3] })], 'DiscardCards')
  const start = projectDecision(view)
  assert.deepEqual(start.state.options, [])
  const first = projectDecision(view, start.selectCard(2))
  assert.equal(first.input(), null)
  const second = projectDecision(view, first.selectCard(1))
  assert.deepEqual(second.input()?.cardIds, [2, 1])
  assert.deepEqual(second.state.availableCards, [1, 2])
  assert.equal(projectDecision(view, second.selectCard(2)).input(), null)
})

test('equipment costs and correlated target sequences preserve order and exact associations', () => {
  const view = room([action('activate', 'UseProgramSkill', [], [], {
    cardIds: [1, 5], minCards: 1, maxCards: 1, targetSeats: [1, 2], minTargets: 1, maxTargets: 1,
    selectableCardTargets: [{ cardId: 5, targetSeat: 1 }, { cardId: 1, targetSeat: 2 }],
  })])
  const skill = projectDecision(view, projectDecision(view).selectAction('activate'))
  assert.equal(skill.state.extraCards[0].zone, 'Equipment')
  const first = projectDecision(view, skill.selectCard(5))
  assert.deepEqual(first.state.availableTargets, [1])
  assert.deepEqual(first.state.selectedTargets, [1])
  assert.deepEqual(first.state.availableCards, [1, 5])
  const other = projectDecision(view, first.selectCard(1))
  assert.deepEqual(other.input()?.targetSeats, [2])
  assert.deepEqual(other.input()?.cardIds, [1])
  const cancelled = projectDecision(view, first.selectTarget(1))
  assert.equal(cancelled.input(), null)
  const final = projectDecision(view, cancelled.selectTarget(1))
  assert.deepEqual(final.input()?.cardIds, [5])
  assert.deepEqual(final.input()?.targetSeats, [1])
  assert.deepEqual(final.state.availableCards, [5])
})

test('ordered sequences and material group costs share the same legal action', () => {
  const view = room([action('spear', 'UseEquipmentEffect', [], [], {
    cardIds: [1, 2, 3], minCards: 2, maxCards: 2, targetSeats: [1, 2, 3], minTargets: 1, maxTargets: 2,
    selectableTargetSequences: [[1, 2], [3]],
    selectableCardGroupTargets: [{ cardIds: [1, 2], targetSeat: 1 }, { cardIds: [2, 1], targetSeat: 2 },
      { cardIds: [1, 3], targetSeat: 3 }],
  })])
  const spear = projectDecision(view, projectDecision(view).selectAction('spear'))
  assert.deepEqual(spear.state.availableTargets, [1, 3])
  const first = projectDecision(view, spear.selectTarget(1))
  assert.deepEqual(first.state.availableCards, [1, 2])
  const second = projectDecision(view, first.selectCard(2))
  const pair = projectDecision(view, second.selectCard(1))
  assert.equal(pair.input(), null)
  assert.deepEqual(projectDecision(view, pair.selectTarget(2)).input()?.targetSeats, [1, 2])
})

test('same suit overrides, distinct suits and paired counts are honored separately', () => {
  const activate = (constraints: Partial<LanAction>) => {
    const view = room([action('skill', 'UseProgramSkill', [], [], {
      cardIds: [1, 2, 3, 4, 5], minCards: 2, maxCards: 2,
      targetSeats: [1, 2], minTargets: 1, maxTargets: 2, ...constraints,
    })])
    return { view, model: projectDecision(view, projectDecision(view).selectAction('skill')) }
  }
  const same = activate({ selectedCardsSameSuit: true, selectableCardSuitOverrides: { 3: 'Spade' } })
  assert.deepEqual(projectDecision(same.view, same.model.selectCard(1)).state.availableCards, [1, 2, 3])
  const distinct = activate({ selectedCardsDistinctSuits: true, selectedCardCountMatchesTargets: true })
  const one = projectDecision(distinct.view, distinct.model.selectCard(1))
  assert.deepEqual(one.state.availableCards, [1, 3, 4, 5])
  const two = projectDecision(distinct.view, one.selectCard(3))
  const first = projectDecision(distinct.view, two.selectTarget(2))
  assert.equal(first.input(), null)
  const second = projectDecision(distinct.view, first.selectTarget(1))
  assert.deepEqual(second.input()?.targetSeats, [2, 1])
  assert.deepEqual(second.selectTarget(2).targets, [1])
  const named = activate({ selectedCardsSameNameOrAllEquipment: true, selectableEquipmentCardIds: [4, 5] })
  assert.deepEqual(projectDecision(named.view, named.model.selectCard(1)).state.availableCards, [1, 3])
  assert.deepEqual(projectDecision(named.view, named.model.selectCard(5)).state.availableCards, [4, 5])
})

test('private deck choices only attach faces from the actual seat projection', () => {
  const view = room([action('deck', 'Choice', [10]), action('other', 'Choice', [99]),
    action('choice:finish', 'Choice')], 'ProgramTopReorder')
  const prompt = view.game!.pendingDecision!
  prompt.choices = [{ id: { value: 'finish' }, description: '', label: '', cards: [], targets: [],
    contentIds: [], parameters: { action: 'finish-top' } }]
  view.game!.privateRevealedCards = [card(10, 'Dodge')]
  view.game!.pendingDecision!.deckReorder = {
    cards: [card(10, 'Dodge'), card(11, 'Slash', 'Heart'), card(12, 'Peach')],
    topCardIds: [12, 11], bottomCardIds: [], choosingBottom: false, requiredTopCount: null,
  }
  const model = projectDecision(view)
  assert.deepEqual(model.state.availableCards, [10])
  assert.deepEqual(model.state.options.map(a => a.id), ['other', 'choice:finish'])
  assert.deepEqual(model.state.extraCards.map(m => m.id), [10])
  assert.equal(model.state.extraCards[0].zone, 'Deck')
  assert.equal(projectDecision(view, model.selectCard(10)).input()?.actionId, 'deck')
  assert.deepEqual(model.state.deckOrder?.top.map(c => c.id), [12, 11])
  assert.equal(model.state.deckOrder?.finishTop?.id, 'choice:finish')
  assert.match(model.state.hint, /♠9 ♥9/)
  assert.equal(projectDecision({ ...view, viewerSeat: 1 }).state.deckOrder, null)
})

test('a borrowed hand is selectable only under an explicit grant, with an opaque fallback otherwise', () => {
  const view = room([action('granted', 'Slash', [99], [1])])
  const other = view.game!.players[1]
  other.hand = [card(99, 'Slash')]
  const hidden = projectDecision(view)
  assert.deepEqual(hidden.state.extraCards, [])
  assert.deepEqual(hidden.state.availableCards, [])
  assert.deepEqual(hidden.state.options, view.actions)
  other.viewerCanUseHand = true
  const granted = projectDecision(view)
  assert.deepEqual(granted.state.availableCards, [99])
  assert.equal(granted.state.extraCards[0].seat, 1)
  const selected = projectDecision(view, granted.selectCard(99))
  assert.deepEqual(selected.state.selectedTargets,[1])
  assert.equal(selected.input()?.actionId, 'granted')
})

test('request IDs are unique v4 UUIDs even on HTTP LAN without randomUUID', () => {
  const ids = new Set(Array.from({ length: 8 }, () => requestId()))
  assert.equal(ids.size, 8)
  for (const id of ids) assert.match(id, /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
})
