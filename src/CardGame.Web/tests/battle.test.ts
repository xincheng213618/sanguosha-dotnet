import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { affiliation, displaySeat, equipmentChanges, generals, orderedPlayers, seatPosition, seatTitle, victory } from '../src/game/board.ts'
import { describe, impact } from '../src/game/visible.ts'
import { appendPublicLog, canMarkIdentity, canQuickConfirm, movedIds, orderedHand, sortedIds } from '../src/game/tableTools.ts'
import { projectDecision } from '../src/game/decision.ts'
import { initialArrangement, arrangementStep } from '../src/game/arrangement.ts'
import { movableReserve, moveReserve } from '../src/game/reserve.ts'
import { playerPiles } from '../src/game/materials.ts'
import { cardNameChoice, hiddenSlot } from '../src/game/selection.ts'
import type { PromptChoice } from '../src/game/protocol.ts'
import { action, card, room } from './fixtures.ts'

test('a restored private reserve locks paid cards and refuses changed prefixes and stale prompts', () => {
  const view = room([],'ProgramTrigger')
  const game = view.game!
  game.players[0].privateReserveCards = [card(20,'Dodge'),card(21,'Slash'),card(22,'Peach')]
  const prompt = game.pendingDecision!
  prompt.isPrivate = true
  prompt.skillPrompt = {name:'七星',skillId:'mobile-god:qixing',title:'七星',instructions:''}
  prompt.choices = [21,22].map(id => ({
    id:{value:'take-' + id},cards:[id],contentIds:[],description:'',label:'',targets:[],
    parameters:{'program-action':'private-reserve-choice','reserve-mode':'exchange-stars',
      'reserve-required':'2','reserve-selected-hand':'1,2','reserve-selected-stars':'20'},
  }))
  const live = initialArrangement(view,prompt)
  assert.ok(live?.kind === 'reserve')
  assert.deepEqual(movableReserve(live),[21,22])
  assert.equal(moveReserve(live,1),live)
  assert.equal(moveReserve(live,20),live)
  const plan = moveReserve(live,22)
  assert.deepEqual(arrangementStep(plan,live,prompt),{actionId:'choice:take-22',remaining:null})
  assert.equal(arrangementStep(plan,{...live,fixedHand:[1,3]},prompt),null)
  assert.equal(arrangementStep(plan,live,{...prompt,revision:prompt.revision+1}),null)
  assert.equal(initialArrangement({...view,viewerSeat:1},prompt),null)
})

test('private hand order survives new draws, drops missing cards and leaves the server snapshot untouched', () => {
  const cards = [card(1,'Crossbow'),card(2,'Slash'),{...card(3,'Slash'),rank:1}]
  const ids = sortedIds(cards,new Map([['Crossbow',{categoryName:'装备'}],['Slash',{categoryName:'基本'}]]))
  assert.deepEqual(ids,[3,2,1])
  assert.deepEqual(cards.map(c => c.id),[1,2,3])
  const afterDraw = orderedHand([card(4,'Dodge'),cards[0],cards[1]],ids)
  assert.deepEqual(afterDraw.map(c => c.id),[2,1,4])
  assert.deepEqual(movedIds(afterDraw,4,2),[4,2,1])
  assert.deepEqual(movedIds(afterDraw,3,2),[2,1,4])
})

test('quick confirmation excludes multi-target subsets, discarded cards and uncertain payments', () => {
  const hit = action('iron','IronChain',[1],[1])
  const view = room([hit,action('two','IronChain',[1],[1,0])])
  const selected = projectDecision(view,projectDecision(view).selectCard(1))
  const ready = projectDecision(view,selected.selectTarget(1))
  assert.equal(ready.state.canConfirm,true)
  assert.equal(canQuickConfirm(ready.state),false)
  assert.equal(canQuickConfirm({...ready.state,actions:[hit]}),true)
  for (const kind of ['DiscardCards','OpeningHand','ProgramTrigger'])
    assert.equal(canQuickConfirm({...ready.state,actions:[hit],prompt:{...ready.state.prompt!,kind}}),false)
})

test('guesses are limited to other living hidden identity seats, and public log tails overlap on reconnect', () => {
  const game = room([]).game!
  const other = game.players[1]
  assert.equal(canMarkIdentity(other,0,game),true)
  assert.equal(canMarkIdentity(other,1,game),false)
  assert.equal(canMarkIdentity({...other,isAlive:false},0,game),false)
  assert.equal(canMarkIdentity({...other,isRoleRevealed:true},0,game),false)
  assert.equal(canMarkIdentity(other,0,{...game,modeKind:'NationalWarLite'}),false)
  const cues = Array.from({length:440},(_,i) => ({kind:'Draw',sequence:i+1,sourceSeat:1,targetSeats:[],label:'',
    revision:2,nature:'Normal',actorName:'甲'}))
  const merged = appendPublicLog(cues.slice(0,395),cues.slice(376))
  assert.deepEqual(merged,cues.slice(40))
  assert.equal(appendPublicLog(merged,cues.slice(376)),merged)
})

test('a new boss stage changes the visible face at impact and preserves the names on earlier public events', () => {
  const game = room([]).game!
  const next = {...game.players[1],generalName:'二阶段',portraitKey:'boss-b',hp:1,maxHp:8}
  const stage = {kind:'Stage',sequence:2,revision:2,sourceSeat:1,targetSeats:[],nature:'Normal',actorName:'甲',
    label:'转为 二阶段 · 体力 8/8',remainingHp:8,maximumHp:8}
  const prior = {kind:'Damage',sequence:1,revision:2,sourceSeat:0,targetSeats:[1],targetNames:['甲'],nature:'Normal',actorName:'乙',label:'−1'}
  const table = impact({current:0,players:game.players,log:[prior]},stage,[game.players[0],next])
  assert.equal(table.players[1].portraitKey,'boss-b')
  assert.equal(table.players[1].hp,8)
  assert.equal(game.players[1].generalName,'甲')
  assert.equal(describe(prior,table.players),'甲 体力 −1')
  assert.equal(describe(stage,table.players),'甲 转为 二阶段 · 体力 8/8')
  assert.equal(describe({...prior,targetNames:undefined},table.players),'二阶段 体力 −1')
  table.players[1].isGeneralPublic = false
  assert.equal(describe(prior,table.players),'2号位 体力 −1')
})

test('rotating seats changes visible numbers and material captions, never native recipients or card IDs', () => {
  const view = room([action('gift','UseProgramSkill',[],[],{minTargets:1,maxTargets:1,targetSeats:[1]})])
  const game = view.game!
  const enemy = game.players[1]
  game.tableOrder = [1,0]
  enemy.isGeneralPublic = false
  assert.deepEqual(orderedPlayers(game).map(p => p.seat),[1,0])
  assert.equal(game.players[0].seat,0)
  assert.equal(displaySeat(1,game.tableOrder),1)
  assert.equal(seatTitle(enemy,0,game.tableOrder),'1号位')
  assert.equal(describe({sequence:1,revision:1,kind:'Damage',targetSeats:[1],sourceSeat:0,label:'−1',actorName:'甲',nature:'Normal'},
    game.players,false,game),'1号位 体力 −1')
  const initial = projectDecision(view)
  assert.match(initial.state.materials.get(7)!.label,/^1号装备/)
  const active = projectDecision(view,initial.selectAction('gift'))
  assert.deepEqual(projectDecision(view,active.selectTarget(1)).input()?.targetSeats,[1])
  enemy.equipmentSlotCapacities = {Weapon:1, Armor:0, OffensiveHorse:2}
  assert.deepEqual(equipmentChanges(enemy),['防具栏已废除','进攻坐骑栏 × 2'])
  enemy.isEquipmentAreaAbolished = true
  assert.deepEqual(equipmentChanges(enemy),['装备区已废除'])
})

test('hidden national generals and private piles are visible only to their seat, including a partial reveal', () => {
  const view = room([])
  const game = view.game!
  game.modeKind = 'NationalWarLite'
  const enemy = game.players[1]
  Object.assign(enemy, {
    isGeneralPublic: false, skills: [], factionId: 'wei', secondaryGeneralName: '乙', secondaryGeneralId: 'b',
    privateReserveCount: 1, privateReserveCards: [card(101, 'Dodge')],
  })
  assert.deepEqual(generals(enemy, 0), {primary: null, secondary: null})
  assert.equal(seatTitle(enemy, 0), '2号位')
  assert.equal(seatTitle(enemy, 1), '甲 / 乙')
  assert.equal(affiliation(enemy, 0, game), '')
  assert.equal(affiliation(enemy, 1, game), '魏')
  assert.deepEqual(playerPiles(enemy, 0)[0].cards, [])
  assert.equal(playerPiles(enemy, 0)[0].count, 1)
  assert.equal(playerPiles(enemy, 1)[0].cards[0].id, 101)
  assert.ok(!projectDecision(view).state.materials.has(101))
  enemy.isSecondaryGeneralPublic = true
  enemy.isFactionRevealed = true
  assert.equal(seatTitle(enemy, 0), '乙')
  assert.equal(affiliation(enemy, 0, game), '魏')
  game.winnerFactionId = 'wei'
  assert.equal(victory(game, view.room), '魏势力获胜')
})

test('each supported seat count has distinct clockwise positions, with the two- and four-player games on top', () => {
  for (let n = 2; n <= 10; n++) {
    const slots = Array.from({length: n - 1}, (_, i) => seatPosition(n, i + 1))
    assert.equal(new Set(slots.map(s => s.className + s.index)).size, n - 1)
    for (const s of slots) {
      if (s.index != null && s.count != null) assert.ok(s.index >= 0 && s.index < s.count)
      if (n <= 4) assert.equal(s.className, 'crown')
    }
  }
})

test('opening hand replacements use the exact server combination and keep unselected cards private', () => {
  const view = room([
    action('confirm','Choice'), action('reroll','Choice'), action('a','Choice',[1]),
    action('b','Choice',[1]), action('c','Choice',[2]),
  ],'OpeningHand')
  const initial = projectDecision(view)
  assert.deepEqual(initial.state.options.map(a => a.id), ['confirm','reroll'])
  const editing = projectDecision(view, initial.selectCard(1))
  assert.deepEqual(editing.state.options.map(a => a.id), ['a','b'])
  assert.equal(editing.input(), null)
  const answer = projectDecision(view, editing.selectAction('b')).input()!
  assert.equal(answer.actionId,'b')
  assert.deepEqual(answer.cardIds,[])
})

test('a selected skill scopes conversion, while a forced hand card must still be confirmed', () => {
  const view = room([
    action('attack','Slash',[1],[1]),
    action('activate','UseProgramSkill',[],[],{ skillId:'skill', minCards:1, maxCards:1, cardIds:[2] }),
    action('convert','Slash',[2],[1], {skillId:'conversion'}),
    action('end','EndPlay'),
  ])
  const scoped = projectDecision(view, projectDecision(view).selectSkill('conversion'))
  assert.deepEqual(scoped.state.availableCards,[2])
  assert.deepEqual(projectDecision(view, scoped.selectSkill('conversion')).state.availableCards,[1,2])
  view.game!.pendingDecision!.forcedHandSelection = {skillId:'lock',lockId:1,phaseToken:3,cardId:1,remainingUses:1}
  const locked = projectDecision(view)
  assert.deepEqual(locked.state.selectedCards,[1])
  assert.equal(locked.input(), null)
  assert.deepEqual(locked.selectCard(1).cards,[1])
  assert.deepEqual(locked.selectCard(2).cards,[1])
  const aimed = projectDecision(view, locked.selectTarget(1))
  assert.equal(aimed.input()?.actionId, 'attack')
  const payment = projectDecision(view, locked.selectAction('activate'))
  assert.deepEqual(payment.state.selectedCards, [])
  assert.deepEqual(projectDecision(view, payment.selectCard(2)).input()?.cardIds,[2])
  assert.equal(projectDecision(view, locked.selectAction('end')).input()?.actionId, 'end')
  view.game!.pendingDecision!.forcedHandSelection.remainingUses = 0
  assert.equal(projectDecision(view).state.lockedCard,null)
})

test('a private staged payment uses only the accepted card toggles and HP, with a separate pay choice', () => {
  const branch = (id: string, selected = false, cards: number[] = []): PromptChoice => ({
    id: {value: id}, label:'', description:'', cards, targets:[], contentIds:[],
    parameters: {'program-action':'mobile-shi-wei-yan','frame-id':'8', branch:id, selected:String(selected)},
  })
  const choices = [
    branch('card-1',true,[1]),branch('card-2',true,[2]),branch('hp-0'),branch('hp-1',true),branch('pay'),branch('decline'),
  ]
  const view = room(choices.map(c => action('choice:' + c.id.value,'Choice', c.cards)), 'ProgramTrigger')
  view.game!.pendingDecision!.skillPrompt = {skillId:'mobile:shi-zhuangshi',name:'壮誓',title:'',instructions:''}
  view.game!.pendingDecision!.choices = choices
  const model = projectDecision(view)
  assert.deepEqual(model.state.selectedCards,[1,2])
  assert.equal(model.state.staged?.count,3)
  assert.equal(model.state.staged?.undo?.id,'choice:card-1')
  assert.equal(model.input()?.actionId,'choice:pay')
  assert.equal(projectDecision(view, model.selectCard(2)).input()?.actionId,'choice:card-2')
  choices[0].parameters.selected = choices[1].parameters.selected = 'false'
  assert.equal(projectDecision(view).state.staged?.undo?.id,'choice:hp-0')
  choices[0].parameters['frame-id'] = '9'
  assert.equal(projectDecision(view).state.staged,null)
})

test('single-rider shop obeys the actual private prompt, command set, and server revision', () => {
  const view = room([action('tactic-1','BuyWushuangOffer',[],[],{offerId:'offer'})],'ProgramTrigger')
  view.game!.wushuang = {
    seat:0, canShop:true, phase:'OpeningTactic', offers:[], purchasedOffers:[], tacticIds:[], extraSkillIds:[],
    level:1, experience:0, experienceToNextLevel:0, tokens:0, rerollCost:1, levelUpCost:1, remainingMilliseconds:15000,
    revision:4, firstNormalSeat:0, extraSkillCapacity:2, freeRerolls:0, replaceableOriginalSkillIds:[], windowId:1, isLocked:false,
  }
  const model = projectDecision(view)
  assert.equal(model.state.options.length,0)
  assert.equal(model.state.shopActions.length,1)
  const input = model.shopInput('tactic-1')!
  assert.equal(input.promptId,11)
  assert.equal(input.expectedRevision,15)
  assert.equal(model.shopInput('tactic-2'),null)
  assert.equal(projectDecision(view,undefined,true).shopInput('tactic-1'),null)
  view.game!.wushuang.seat = 1
  assert.equal(projectDecision(view).shopInput('tactic-1'),null)
})

test('opaque target slots cannot be mistaken for a known face or a named card', () => {
  const names = new Map([['Slash','杀']])
  const choice: PromptChoice = {id:{value:'a'},label:'',description:'',cards:[],targets:[1],contentIds:[],
    parameters:{'program-action':'qizheng',branch:'hand',value:'0',kind:'Slash'}}
  assert.equal(hiddenSlot(choice),0)
  assert.equal(cardNameChoice(choice,names),null)
  choice.parameters = {'recorded-kind':'Slash'}
  assert.equal(hiddenSlot(choice),null)
  assert.equal(cardNameChoice(choice,names),'Slash')
  choice.cards = [1]
  assert.equal(cardNameChoice(choice,names),null)
})
