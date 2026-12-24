import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { projectDecision } from '../src/game/decision.ts'
import type { LanAction, PromptChoice, RoomView } from '../src/game/protocol.ts'
import { jinzhiSkill } from '../src/game/selection.ts'
import { action, card, player, room } from './fixtures.ts'

const longhun = 'shanhe:longhun-3023'
function onRail(view: RoomView, id: string, name = '龙魂') {
  view.game!.players[0].secondaryGeneralId = 'second'
  view.game!.players[0].secondarySkills = [{ id, name, description:'' }]
  return view
}
function paid(id: string, kind: string, cards: number[], targets: number[], skillId = longhun) {
  return action(id,'UseProgramSkill',[],[],{
    skillId, playedCardKind:kind, minCards:2, maxCards:2, cardIds:cards, selectedCardsSameSuit:true,
    targetSeats:targets, minTargets:targets.length ? 1 : 0, maxTargets:targets.length ? 1 : 0,
  })
}
function table() {
  const view = onRail(room([
    action('raw','Slash',[4],[1]),
    action('single-heart','Peach',[1],[0],{skillId:longhun,playedCardKind:'Peach'}),
    action('single-east','Slash',[2],[1],{skillId:longhun,playedCardKind:'FireSlash'}),
    action('single-west','Slash',[2],[2],{skillId:longhun,playedCardKind:'FireSlash'}),
    paid('hearts','Peach',[1,5],[]), paid('diamonds','FireSlash',[2,3,4],[1,2]),
    action('end','EndPlay'),
  ]), longhun)
  view.game!.players.push(player(2))
  const me = view.game!.players[0]
  me.hand = [card(1,'Dodge','Heart'),card(2,'Dodge','Diamond'),card(3,'Slash','Club'),card(4,'FireSlash','Diamond')]
  view.actions[5].selectableCardSuitOverrides = {3:'Diamond'}
  return view
}

test('龙魂从一张手牌切到手牌加装备，原单张和双张分别使用原生与支付命令', () => {
  const view = table()
  const start = projectDecision(view)
  assert.deepEqual(start.state.availableCards, [4])
  assert.equal(projectDecision(view,start.selectCard(4)).input()?.actionId,'raw')
  const active = projectDecision(view,start.selectSkill(longhun))
  assert.deepEqual(active.state.options,[])
  assert.deepEqual(active.state.availableCards.slice().sort(),[1,2,3,4,5])
  assert.equal(active.state.hint,'请选择至多两张同花色的牌')
  assert.equal(active.input(),null)
  const one = projectDecision(view,active.selectCard(1))
  assert.equal(one.state.materialKind,'Peach')
  assert.deepEqual(one.state.availableCards,[1,5])
  assert.deepEqual(one.state.selectedTargets,[0])
  assert.equal(one.input()?.actionId,'single-heart')
  assert.deepEqual(one.input()?.cardIds,[])
  assert.deepEqual(one.input()?.targetSeats,[])
  assert.deepEqual(one.selectCard(2).cards,[1])
  const two = projectDecision(view,one.selectCard(5))
  assert.equal(two.state.materialKind,'Peach')
  assert.equal(two.input()?.actionId,'hearts')
  assert.deepEqual(two.input()?.cardIds,[1,5])
  assert.deepEqual(two.input()?.targetSeats,[])
  assert.deepEqual(two.state.options,[])
  assert.equal(projectDecision(view,two.selectCard(5)).input()?.actionId,'single-heart')
  assert.equal(projectDecision(view,two.selectSkill(longhun)).state.hasSelection,false)
})

test('只可作为双牌材料的原生火杀不能单张转化，合法花色修正和目标选择随张数重算', () => {
  const view = table()
  const active = projectDecision(view,projectDecision(view).selectSkill(longhun))
  const raw = projectDecision(view,active.selectCard(4))
  assert.equal(raw.input(),null)
  assert.equal(raw.state.materialKind,undefined)
  assert.match(raw.state.hint,/继续选择同花色/)
  assert.deepEqual(raw.state.availableTargets,[])
  const single = projectDecision(view,active.selectCard(2))
  assert.equal(single.state.materialKind,'FireSlash')
  assert.deepEqual(single.state.availableTargets,[1,2])
  const west = projectDecision(view,single.selectTarget(2))
  assert.equal(west.input()?.actionId,'single-west')
  const pair = projectDecision(view,west.selectCard(3))
  assert.deepEqual(pair.state.selectedTargets,[2])
  assert.deepEqual(pair.input()?.cardIds,[2,3])
  assert.deepEqual(pair.input()?.targetSeats,[2])
  assert.equal(pair.input()?.actionId,'diamonds')
  assert.equal(projectDecision(view,pair.selectTarget(2)).input(),null)
  view.actions[5].targetSeats = [1]
  assert.deepEqual(projectDecision(view,projectDecision(view,single.selectTarget(2)).selectCard(3)).input()?.targetSeats,[1])
  view.actions[5].selectableCardSuitOverrides = undefined
  assert.equal(projectDecision(view,projectDecision(view).selectSkill(longhun)).state.availableCards.includes(3),false)
  assert.deepEqual(projectDecision(view,active.selectCard(2)).state.availableCards,[2,4])
  assert.equal(projectDecision(view,west.selectCard(3)).input(),null)
})

test('仅剩双张可用时从技能栏直接进入付牌，按原命令选择目标', () => {
  const view = table()
  view.actions = [view.actions[5]]
  const active = projectDecision(view,projectDecision(view).selectSkill(longhun))
  assert.deepEqual(active.state.options,[])
  const first = projectDecision(view,active.selectCard(3))
  assert.equal(first.state.materialKind,undefined)
  assert.equal(first.input(),null)
  const pair = projectDecision(view,first.selectCard(2))
  assert.equal(pair.state.materialKind,'FireSlash')
  assert.equal(pair.input(),null)
  const ready = projectDecision(view,pair.selectTarget(2))
  assert.equal(ready.input()?.actionId,'diamonds')
  assert.deepEqual(ready.input()?.cardIds,[3,2])
  assert.deepEqual(ready.input()?.targetSeats,[2])
})

test('技能栏之外的动作仍可达，蛊惑、同材料多来源及锦织须显式选择', () => {
  const other = table()
  other.game!.players[0].secondaryGeneralId = undefined
  assert.equal(projectDecision(other).state.railSkills.has(longhun), false)
  assert.deepEqual(projectDecision(other).state.options.map(a => a.id),['hearts','diamonds'])
  other.game!.players[0].secondarySkills = []
  assert.deepEqual(projectDecision(other).state.options.map(a => a.id),['hearts','diamonds'])
  const guhuo = onRail(room(['Slash','Duel'].map(kind => action(kind,kind,[1],[1],{
    skillId:'classic:guhuo', playedCardKind:kind,
  }))), 'classic:guhuo','蛊惑')
  const declare = projectDecision(guhuo,projectDecision(guhuo).selectSkill('classic:guhuo'))
  const names = projectDecision(guhuo,declare.selectCard(1))
  assert.equal(names.input(),null)
  assert.deepEqual(names.state.options,guhuo.actions)
  assert.equal(projectDecision(guhuo,names.selectAction('Duel')).input()?.actionId,'Duel')

  const alternatives = [paid('A','Peach',[1,2],[]),paid('B','Peach',[1,2],[])]
  const ambiguous = onRail(room(alternatives), longhun)
  const branch = projectDecision(ambiguous,projectDecision(ambiguous).selectSkill(longhun))
  assert.deepEqual(branch.state.options,alternatives)
  assert.equal(branch.input(),null)
  const jinzhi = onRail(room([paid('peach','Peach',[1,2],[],jinzhiSkill),
    paid('slash','Slash',[1,2],[1],jinzhiSkill)]),jinzhiSkill,'锦织')
  const start = projectDecision(jinzhi,projectDecision(jinzhi).selectSkill(jinzhiSkill))
  const ready = projectDecision(jinzhi,projectDecision(jinzhi,start.selectCard(2)).selectCard(1))
  assert.equal(ready.input(),null)
  assert.deepEqual(ready.state.options,jinzhi.actions)
  assert.deepEqual(projectDecision(jinzhi,ready.selectAction('slash')).input()?.cardIds,[2,1])
})

function choice(name: string, cards: number[], parameters: Record<string,string>, targets: number[] = []): PromptChoice {
  return { id:{value:name}, cards, parameters, targets, contentIds:[], label:name, description:name }
}
function response(choices: PromptChoice[], kind: string) {
  const actions: LanAction[] = choices.map(c => action('choice:' + c.id.value,'Choice',c.cards,c.targets,{
    skillId:c.parameters['conversion-skill-id'], isDecline:c.id.value === 'pass',
  }))
  const view = onRail(room(actions,kind), longhun)
  view.game!.pendingDecision!.choices = choices
  return view
}

test('响应只延伸已发布的完整牌组，放弃和单张均独立可选', () => {
  const source = {'conversion-skill-id':longhun}
  const view = response([choice('one',[1],source),choice('pair',[1,2],source),
    choice('other',[3,4],source),choice('pass',[],{})],'RespondDodge')
  const active = projectDecision(view,projectDecision(view).selectSkill(longhun))
  const one = projectDecision(view,active.selectCard(1))
  assert.deepEqual(one.state.availableCards,[1,2])
  assert.equal(one.input()?.actionId,'choice:one')
  assert.equal(projectDecision(view,one.selectCard(2)).input()?.actionId,'choice:pair')
  assert.equal(projectDecision(view,one.selectAction('choice:pass')).input()?.actionId,'choice:pass')
})

test('带所属席位的暗牌、牌名和内容选项不能由人物预选或回车代答', () => {
  for (const entry of [
    choice('opaque',[],{'hand-slot':'0',kind:'Slash'},[1]),
    choice('opaque-slot',[],{'slot-index':'1'},[1]),
    choice('name',[],{'recorded-kind':'Slash'},[1]),
    choice('owner',[],{'card-owner-seat':'1'},[1]),
    {...choice('content',[],{},[1]),contentIds:['classic:guan-yu']},
  ]) {
    const view = response([entry],'ProgramTrigger')
    view.game!.pendingDecision!.skillPrompt = {skillId:'test',name:'选择',title:'选择',instructions:''}
    const start = projectDecision(view)
    assert.equal(start.input(),null)
    assert.deepEqual(start.state.options,view.actions)
    assert.deepEqual(start.state.selectedTargets,[])
    assert.deepEqual(start.state.availableTargets,[])
    assert.equal(projectDecision(view,start.selectTarget(1)).input(),null)
    const chosen = projectDecision(view,start.selectAction(view.actions[0].id)).input()!
    assert.equal(chosen.actionId,'choice:' + entry.id.value)
    assert.deepEqual(chosen.cardIds,[])
    assert.deepEqual(chosen.targetSeats,[])
  }
})
