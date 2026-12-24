import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
import type { PromptChoice, RoomInput, RoomView } from '../src/game/protocol'

// These deliberately narrow player-safe snapshots exercise decisions that
// would otherwise require a rare general, target combination and deck order.
async function show(page: Page, start: RoomView, answer:(input: RoomInput, view:RoomView) => RoomView | null) {
  const sent:RoomInput[] = []
  let current = start
  const roomId = start.room.id = '919191'
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(id => sessionStorage.setItem('card.seat', JSON.stringify({
    roomId:id,token:'a'.repeat(64),seat:0,
  })), roomId)
  await page.route('**/api/rooms/' + roomId, r => r.fulfill({json:current}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(current))))
  await page.route('**/api/rooms/' + roomId + '/input', async route => {
    const input = route.request().postDataJSON() as RoomInput
    sent.push(input)
    const next = answer(input,current)
    if (next) {
      next.room.id = roomId
      next.version = current.version + 1
      next.game!.revision = input.expectedRevision + 1
      const p = next.game!.pendingDecision!
      p.revision = next.game!.revision
      p.promptId.value = input.promptId + 1
      current = next
    }
    await route.fulfill({json:{view:current,accepted:!!next,error:next ? null : '请继续当前操作'}})
  })
  await page.goto('/')
  await expect(page.locator('.decision')).toBeVisible()
  return sent
}

function prompt(choices:PromptChoice[]) {
  const view = room(choices.map(c => action('choice:' + c.id.value,'Choice',c.cards,c.targets,{label:c.label})),'ProgramTrigger')
  const pending = view.game!.pendingDecision!
  pending.skillPrompt = {name:'选择',title:'选择',instructions:'',skillId:'fixture:selection'}
  pending.choices = choices
  return view
}
const choice = (id:string,cards:number[],parameters:Record<string,string>,targets:number[]=[]):PromptChoice =>
  ({id:{value:id}, description:id,label:id,cards,parameters,targets,contentIds:[]})

const normal = () => room([action('attack','Slash',[1],[1]), action('end','EndPlay')])

test('sole opponent is only preselected and a private hand back binds to a single use', async ({page}) => {
  const view = room([action('take','Snatch',[1],[1],{label:'顺手牵羊'}), action('end','EndPlay')])
  view.game!.players[0].hand[0] = card(1,'Snatch')
  view.game!.players[1].hand = [{...card(2401,'Peach'),publicHandOwnerSeat:1}]
  const sent = await show(page,view,()=>normal())
  const recipient = page.locator('.fighter:not(.self) .face').first()
  const choices = page.getByRole('button',{name:/顺手牵羊 · 暗手牌位/})
  await page.keyboard.press('1')
  await expect(recipient).toHaveAttribute('aria-pressed','true')
  await expect(choices).toHaveCount(4)
  await expect(choices.first().locator('.concealed-card')).toBeVisible()
  await expect(page.locator('.action-options')).not.toContainText('Peach')
  await page.keyboard.press('Enter')
  await expect(choices.first()).toBeFocused()
  await recipient.click()
  await expect(recipient).toHaveAttribute('aria-pressed','false')
  await expect(choices).toHaveCount(0)
  await recipient.click()
  await expect(choices).toHaveCount(4)
  await page.keyboard.press('Escape')
  await expect(choices).toHaveCount(0)
  expect(sent).toHaveLength(0)
  await page.keyboard.press('1')
  await choices.nth(2).click()
  await expect.poll(() => sent.map(s=>[s.actionId,s.targetHandSlot,s.cardIds,s.targetSeats])).toEqual([['take',2,[],[]]])
})

test('a forced hand permits a separate published Hulao weapon recast', async ({page}) => {
  const view = normal()
  view.room.modeId = 'activity:hulao-2022'
  view.actions.push(action('recast','Recast',[4],[],{label:'重铸武器'}))
  view.game!.pendingDecision!.forcedHandSelection = {skillId:'lock',lockId:1,phaseToken:3,cardId:1,remainingUses:1}
  const sent = await show(page,view,()=>normal())
  await expect(page.locator('.hand-card[data-card-id="1"]')).toHaveAttribute('aria-pressed','true')
  await expect(page.locator('.hand-card[data-card-id="4"]')).toHaveAttribute('aria-disabled','true')
  await page.getByRole('button',{name:'重铸武器'}).click()
  await expect.poll(() => sent.map(s=>s.actionId)).toEqual(['recast'])
})

test('combined card enhancements stay local until one published combination is confirmed', async ({page}) => {
  const effect = (option:string,mask?:number): PromptChoice => {
    const c = choice(option + (mask ?? ''),[],{
      'program-action':'current-card-enhancement','frame-id':'162','enhancement-option':option,
    })
    if (mask) c.parameters = {...c.parameters,'maximum-options':'2','enhancement-selection':String(mask)}
    return c
  }
  const view = prompt([effect('ExtraTarget'),effect('Uncancelable'),effect('DrawAfterDamage'),effect('finish'),
    ...[1,4,5,8,9,12].map(m => effect('confirm',m))])
  const sent = await show(page,view,()=>normal())
  const buttons = page.locator('.action-options button')
  await expect(buttons).toHaveCount(3)
  await buttons.nth(2).click()
  await buttons.first().click()
  await expect(buttons.nth(1)).toBeDisabled()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button',{name:'确认效果'})).toBeDisabled()
  await buttons.nth(1).click()
  await buttons.nth(2).click()
  expect(sent).toHaveLength(0)
  await page.getByRole('button',{name:'确认效果'}).click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['choice:confirm12'])
})

test('Jinzhi keeps one local payment and binds the chosen output to its matching legal action', async ({page}) => {
  const pool = [[1,3],[2,5]]
  const plays = pool.flatMap(ids => ['FireSlash','Peach','Alcohol'].map(kind =>
    action(kind + ids.join('-'),'UseProgramSkill',[],[],{
      label:'转换为' + kind,skillId:'wushuang:skill-3252',playedCardKind:kind,cardIds:ids,minCards:2,maxCards:2,
      minTargets:kind === 'Alcohol' ? 0 : 1,maxTargets:kind === 'Alcohol' ? 0 : 1,
      targetSeats:kind === 'Alcohol' ? [] : kind === 'Peach' ? [0] : [1],
    })))
  const view = room([...plays,action('end','EndPlay')])
  const sent = await show(page,view,()=>normal())
  await page.getByRole('button',{name:'发动锦织'}).click()
  await page.keyboard.press('3')
  await expect(page.locator('[data-card-id="2"]')).toHaveAttribute('aria-disabled','true')
  await page.keyboard.press('1')
  await expect(page.locator('.action-options button')).toHaveCount(3)
  const output = (kind:string) => page.locator('.action-options button').filter({has:page.locator('[data-kind="' + kind + '"]')})
  await output('Peach').click()
  await expect(page.locator('.self .face')).toHaveAttribute('aria-pressed','true')
  await output('FireSlash').click()
  await expect(page.locator('.station .face')).toHaveAttribute('aria-pressed','true')
  await page.locator('.station .face').click()
  await expect(page.locator('.decision .primary')).toBeDisabled()
  await page.locator('.station .face').click()
  expect(sent).toHaveLength(0)
  await page.locator('.decision .primary').click()
  await expect.poll(() => sent.map(i => [i.actionId,i.cardIds,i.targetSeats])).toEqual([['FireSlash1-3',[3,1],[1]]])
})

test('Zhiheng selects all legal hand cards, preserves selected equipment, and leaves protected cards in place', async ({page}) => {
  const view = room([action('skill','UseProgramSkill',[],[],{
    skillId:'boundary:zhiheng', label:'制衡', minCards:1,maxCards:4,cardIds:[1,3,4,5],
  })])
  const sent = await show(page,view,()=>normal())
  await page.locator('.action-options button').click()
  await page.locator('.gear button').click()
  await page.getByRole('button',{name:'全选手牌'}).click()
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(3)
  await expect(page.locator('[data-card-id="2"]')).toHaveAttribute('aria-pressed','false')
  expect(sent).toHaveLength(0)
  await page.locator('.decision .primary').click()
  await expect.poll(() => sent.map(i => i.cardIds)).toEqual([[5,1,3,4]])
})

test('Guanxu previews original positions privately, then discards only an offered triple', async ({page}) => {
  const operation = (option:string) => ({'program-action':'wushuang-original','frame-id':'18',option})
  const hands = [card(10,'Slash'),card(11,'Slash','Heart'),card(12,'Dodge'),card(13,'Peach')]
  const top = [card(20,'Dodge'),card(21,'Dodge','Club'),card(22,'Slash'),card(23,'Peach'),card(24,'Crossbow')]
  const first = prompt([...hands.flatMap(h => top.map(t => choice('swap-' + h.id + '-' + t.id,[h.id,t.id],
    operation('guanxu-exchange'),[1]))),choice('finish',[],operation('finish'))])
  const second = prompt([choice('discard',[10,20,12],operation('guanxu-discard'),[1])])
  first.game!.pendingDecision!.isPrivate = second.game!.pendingDecision!.isPrivate = true
  first.game!.privateRevealedCards = [...hands,...top]
  second.game!.privateRevealedCards = [hands[0],top[0],hands[2],hands[3]]
  await page.setViewportSize({width:390,height:844})
  const sent = await show(page,first,input => input.actionId === 'choice:swap-11-20' ? second : normal())
  const picker = page.getByRole('region',{name:'观虚选牌'})
  const deck = picker.getByRole('group',{name:'牌堆顶'})
  const hand = picker.getByRole('group',{name:'2 号手牌'})
  await expect(deck.locator('button')).toHaveCount(5)
  await hand.locator('button').nth(1).click()
  const swap = page.getByRole('button',{name:'确认交换'})
  await expect(swap).toBeDisabled()
  await deck.locator('button').first().click()
  await expect(deck.locator('button').first()).toHaveAccessibleName(/Slash ♥9/)
  await expect(hand.locator('button').nth(1)).toHaveAccessibleName(/Dodge ♠9/)
  await expect(deck.locator('button').nth(1)).toHaveAccessibleName(/Dodge ♣9/)
  await deck.locator('button').first().click({button:'right'})
  await expect(deck.locator('button').first()).toHaveAccessibleName(/Dodge ♠9/)
  await expect(swap).toBeDisabled()
  expect(sent).toHaveLength(0)
  await deck.locator('button').first().click()
  await hand.locator('button').nth(1).click()
  await swap.click()
  await expect(deck).toHaveCount(0)
  await expect(hand.locator('button').last()).toBeDisabled()
  for (const i of [2,0,1]) await hand.locator('button').nth(i).click()
  await page.getByRole('button',{name:'确认弃置'}).click()
  await expect.poll(() => sent.map(i => [i.actionId,i.cardIds,i.targetSeats])).toEqual([
    ['choice:swap-11-20',[],[]],['choice:discard',[],[]],
  ])
})

test('inspection explains public restrictions and non-judging instruments while retaining private forecasts', async ({page}) => {
  const view = normal()
  const game = view.game!
  const [me,opponent] = game.players
  view.handGuidance = [{cardId:2,canPlay:false,reason:'ResponseOnly',message:'这张牌仅可用于响应。'}]
  me.hasAlcoholEffect = true
  me.alcoholDamageBonus = 2
  me.originalHandEntities = [{name:'本局初牌',stateId:'first',skillId:'first',remainingCount:1,cardIds:[1]}]
  me.mouCaoPiControls = [{kind:'CannotRespond'}]
  me.issuedPlayPhaseSuitUseAllowances = [{suits:['Heart'],expiry:'ActualTurnEnd'}]
  game.turnProhibitedPhysicalCards = [
    {recipientSeat:0,turnNumber:4,turnSeat:0,cardIds:[2]},
    {recipientSeat:0,turnNumber:3,turnSeat:0,cardIds:[3]},
  ]
  opponent.sourceCurses = [{sourceSeat:0,actualDrawCount:0,card:card(12,'Slash')}]
  opponent.judgment = [{...card(14,'Peach'),qinJudgmentSlot:'Indulgence'}]
  game.friendPredictions = [
    {ownerSeat:0,predictionId:1,values:['trick','red','basic'],index:1,correct:1,revealed:false},
    {ownerSeat:1,predictionId:2,values:['private-forecast'],index:0,correct:0,revealed:false},
  ]
  const sent = await show(page,view,()=>null)
  await expect(page.locator('.hand-card').nth(0)).toHaveAccessibleName(/本局初牌/)
  await expect(page.locator('.hand-card').nth(1)).toHaveAccessibleName(/本回合不能使用或打出/)
  await expect(page.locator('.hand-card').nth(2)).not.toHaveAccessibleName(/本回合不能/)
  await page.locator('[data-card-id="2"]').hover()
  await expect(page.getByRole('tooltip')).toContainText('这张牌仅可用于响应。')
  await page.locator('.self .info-button').click()
  const info = page.locator('dialog[open]')
  for (const text of ['酒效 +2','不能响应其他角色','♥ 无距离和次数限制','演策 · 仅自己可见','红色 → 基本牌'])
    await expect(info).toContainText(text)
  await page.keyboard.press('Escape')
  await page.locator('.station .info-button').click()
  await expect(info).not.toContainText('private-forecast')
  await expect(info).toContainText('咒 · 1')
  await info.getByRole('button',{name:/琴 · 占据/}).click()
  await expect(info).toContainText('占据【乐不思蜀】副区域，不执行判定')
  expect(sent).toHaveLength(0)
})

test('an equipment storage response exposes the owner’s card but only the other seat’s storage count', async ({page}) => {
  await page.setViewportSize({width:390,height:844})
  const view = room([action('choice:grain','Choice',[8],[],{label:'打出闪'}),
    action('choice:pass','Choice',[],[],{isDecline:true,label:'承受伤害'})],'RespondDodge')
  const game = view.game!
  game.players[0].woodenOxGrainCount = 1
  game.players[0].woodenOxGrain = [{...card(8,'Dodge'),displayName:'闪'}]
  game.players[1].woodenOxGrainCount = 1
  game.players[1].woodenOxGrain = [{...card(99,'Peach'),displayName:'隐藏牌面'}]
  game.pendingDecision!.choices = [choice('grain',[8],{response:'dodge'}),choice('pass',[],{response:'take-damage'})]
  const sent = await show(page,view,()=>normal())
  await page.locator('.station .info-button').click()
  const hidden = page.getByRole('dialog').locator('.pile-row').filter({hasText:'木牛流马'})
  await expect(hidden).toContainText('1')
  await expect(hidden.locator('.card-face')).toHaveCount(0)
  await page.keyboard.press('Escape')
  await page.locator('.self .info-button').click()
  await expect(page.getByRole('dialog').locator('.pile-row').filter({hasText:'木牛流马'}).locator('.card-face')).toHaveCount(1)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button',{name:'规则',exact:true})).toBeVisible()
  await page.locator('.available-materials button').click()
  await expect(page.getByText('隐藏牌面')).toHaveCount(0)
  expect(sent).toHaveLength(0)
  await page.locator('.decision .actions .primary').click()
  await expect.poll(() => sent.map(input => input.actionId)).toEqual(['choice:grain'])
})

test('discard advice selects only current cards and allows changing the fee before confirmation', async ({page}) => {
  const view = room([action('discard','DiscardCards',[],[],{
    minCards:2,maxCards:2,cardIds:[1,2,3],recommendedCardIds:[2,3],
  })],'DiscardCards')
  view.game!.pendingDecision!.requiredCardCount = 2
  view.game!.pendingDecision!.validCardIds = [1,2,3]
  const sent = await show(page,view,()=>normal())
  await page.getByRole('button',{name:'推荐弃牌'}).click()
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(2)
  expect(sent).toHaveLength(0)
  await page.keyboard.press('2')
  const discard = page.getByRole('button',{name:'弃置',exact:true})
  await expect(discard).toBeDisabled()
  await page.keyboard.press('1')
  await discard.click()
  await expect.poll(() => sent.map(s => s.cardIds)).toEqual([[3,1]])
})

test('sorting and dragging are local, number keys follow the current layout, and double click confirms once', async ({page}) => {
  const view = room([1,2,3,4].map(id => action('card-' + id,'Equip',[id])))
  view.game!.players[0].hand.reverse()
  const sent = await show(page,view,()=>normal())
  const hand = page.locator('.hand-card')
  const ids = () => hand.evaluateAll(nodes => nodes.map(n => Number(n.getAttribute('data-card-id'))))
  const before = await ids()
  await page.getByRole('button',{name:'整理手牌'}).click()
  const sorted = await ids()
  expect(sorted).not.toEqual(before)
  await page.keyboard.press('1')
  await expect(hand.first()).toHaveAttribute('aria-pressed','true')
  await hand.first().press('Shift+ArrowRight')
  expect(await ids()).toEqual([sorted[1],sorted[0],...sorted.slice(2)])
  await expect(hand.nth(1)).toHaveAttribute('aria-pressed','true')
  await hand.nth(1).click({button:'right'})
  await expect(hand.nth(1)).toHaveAttribute('aria-pressed','false')
  const a = await hand.first().boundingBox()
  const b = await hand.nth(2).boundingBox()
  await page.mouse.move(a!.x + 10,a!.y + 20)
  await page.mouse.down()
  await page.mouse.move(b!.x + 10,b!.y + 20,{steps:10})
  await page.mouse.up()
  expect(await ids()).toEqual([sorted[0],sorted[2],sorted[1],sorted[3]])
  expect(sent).toHaveLength(0)
  await hand.first().dblclick({position:{x:10,y:24}})
  await expect.poll(() => sent.map(input => input.actionId)).toEqual(['card-' + sorted[0]])
})

test('a guess never leaves this seat and disappears on an actual role reveal', async ({page}) => {
  const sent = await show(page,normal(),() => {
    const next = normal()
    Object.assign(next.game!.players[1],{role:'Rebel',isRoleRevealed:true})
    return next
  })
  const guess = page.locator('.identity-seal.guess')
  await expect(guess).toHaveCount(1)
  await guess.click()
  await page.getByRole('button',{name:'忠臣',exact:true}).click()
  await expect(guess).toHaveAccessibleName(/猜测为忠臣/)
  await guess.click()
  await page.getByRole('button',{name:'清除标记',exact:true}).click()
  await expect(guess).toHaveText('?')
  await guess.click()
  await page.getByRole('button',{name:'内奸',exact:true}).click()
  await page.keyboard.press('1')
  await page.locator('.station .face').click()
  await page.locator('.arena').click({position:{x:8,y:8},button:'right'})
  await expect(page.locator('.hand-card').first()).toHaveAttribute('aria-pressed','false')
  expect(sent).toHaveLength(0)
  await page.keyboard.press('1')
  await page.locator('.station .face').dblclick()
  await expect(guess).toHaveCount(0)
  await expect(page.locator('.station .identity-seal')).toHaveText('反')
  expect(sent.map(s => s.actionId)).toEqual(['attack'])
  expect(JSON.stringify(sent)).not.toContain('内奸')
})

test('journal filters use public sources and targets and never submit a decision', async ({page}) => {
  const view = normal()
  const actor = {revision:1,nature:'Normal',sourceSeat:0,actorName:'乙'}
  view.cues = [
    {...actor,sequence:1,kind:'Card',targetSeats:[1],label:'杀'},
    {...actor,sequence:2,kind:'Recovery',targetSeats:[0],label:'+1'},
    {...actor,sequence:3,kind:'Skill',sourceSeat:1,targetSeats:[],label:'观星'},
  ]
  const sent = await show(page,view,()=>null)
  await page.keyboard.press('l')
  await expect(page.locator('.log p')).toHaveCount(3)
  await page.getByLabel('战报席位').selectOption('1')
  await expect(page.locator('.log p')).toHaveCount(2)
  await page.getByLabel('战报类别').selectOption({label:'用牌 / 响应'})
  await expect(page.locator('.log p')).toHaveCount(1)
  await expect(page.locator('.log')).toContainText('杀')
  await page.keyboard.press('Control+f')
  await page.keyboard.type('abc')
  await page.getByRole('button',{name:'无匹配记录，清除筛选'}).click()
  await expect(page.locator('.log p')).toHaveCount(3)
  await page.keyboard.press('Escape')
  await expect(page.locator('.journal')).toHaveCount(0)
  expect(sent).toHaveLength(0)
})

test('tactic badges open the local loadout with current slot limits and timed effects', async ({page}) => {
  const view = normal()
  const self = view.game!.players[0]
  self.shanheTactics = [{id:'a', skillId:'a', name:'勇武', description:'增加出杀次数', rarity:2},
    {id:'b',name:'坚守',description:'提高体力上限'}]
  self.skills = [{id:'a',name:'勇武',description:'增加出杀次数'}]
  view.skillProgress = [{contentId:'a',progressText:'已出杀 1 次',stateText:'',description:'增加出杀次数'}]
  self.equipmentSlotCapacities = {Armor:0,Treasure:2}
  self.activeEffects = [{skillId:'a',skillName:'剑阵',description:'增加攻击范围',sourceSeat:1,
    remainingUses:1,sourceSeatDisplayNumber:2,expiry:'NextSourceTurnStart'}]
  const sent = await show(page,view,()=>null)
  await page.getByRole('button',{name:'查看战法 2 项'}).click()
  const detail = page.getByRole('dialog')
  await expect(detail.locator('.player-tactics')).toContainText('提高体力上限')
  await expect(detail.locator('.player-tactics')).toContainText('已出杀 1 次')
  await expect(detail.getByText('勇武',{exact:true})).toHaveCount(1)
  await expect(detail).toContainText('防具栏已废除')
  await expect(detail).toContainText('宝物栏 × 2')
  await expect(detail).toContainText('2 号位下个回合开始时失效')
  await page.keyboard.press('Escape')
  await page.locator('.station .info-button').click()
  await expect(detail.locator('.player-tactics')).toHaveCount(0)
  expect(sent).toHaveLength(0)
})

test('a rescue highlights the dying player and leaves a national reveal available after selecting a peach', async ({page}) => {
  await page.setViewportSize({width:390,height:844})
  const view = room([
    action('choice:save','Choice',[1],[1],{label:'使用桃救援',playedCardKind:'Peach'}),
    action('choice:pass','Choice',[],[],{isDecline:true,label:'放弃'}),
    action('reveal','RevealGeneral',[],[],{generalSlot:'Secondary',label:'明置副将'}),
  ],'RescueDying')
  const game = view.game!
  game.modeKind = 'NationalWarLite'
  game.players[1].hp = -1
  game.players[0].hand[0] = {...game.players[0].hand[0],displayName:'桃',kind:'Peach'}
  game.pendingDecision!.targetSeat = 1
  game.pendingDecision!.choices = [choice('save',[1],{response:'peach'},[1]),choice('pass',[],{response:'let-die'})]
  const sent = await show(page,view,()=>normal())
  await expect(page.locator('.fighter.rescue .fallen-seal')).toHaveText('濒死')
  await expect(page.locator('.hint')).toContainText('还需回复 2 点体力')
  await page.keyboard.press('1')
  await expect(page.getByRole('button',{name:'明置副将'})).toBeVisible()
  await expect(page.getByRole('button',{name:'放弃本次救援'})).toBeVisible()
  expect(sent).toHaveLength(0)
  await page.keyboard.press('Enter')
  await expect(page.locator('.decision')).toHaveAttribute('data-prompt','PlayCard')
  expect(sent.map(input => input.actionId)).toEqual(['choice:save'])
})

test('a targetless iron chain is recast only through its explicit action', async ({page}) => {
  const view = room([action('recast','Recast',[1]),action('chain','IronChain',[1],[1]),action('end','EndPlay')])
  view.game!.players[0].hand[0].kind = 'IronChain'
  const sent = await show(page,view,()=>normal())
  await page.locator('.hand-card').first().dblclick({position:{x:12,y:24}})
  await page.keyboard.press('Enter')
  expect(sent).toHaveLength(0)
  await page.getByRole('button',{name:'重铸',exact:true}).click()
  await expect.poll(() => sent.map(input => input.actionId)).toEqual(['recast'])
})

test('keyboard repeats, guide and rejected end play preserve the original target draft', async ({page}) => {
  const sent = await show(page,normal(),input => input.actionId === 'attack' ? normal() : null)
  await page.keyboard.down('1')
  await page.keyboard.down('1')
  await page.keyboard.up('1')
  const hand = page.locator('.hand-card').first()
  await expect(hand).toHaveAttribute('aria-pressed','true')
  await page.keyboard.down('F1')
  await page.keyboard.down('F1')
  await page.keyboard.up('F1')
  await expect(page.getByRole('dialog')).toBeVisible()
  await page.keyboard.press('1')
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(hand).toHaveAttribute('aria-pressed','true')
  const target = page.locator('.station .face')
  await expect(target).toHaveAttribute('aria-pressed','true')
  await target.click()
  await expect(target).toHaveAttribute('aria-pressed','false')
  await target.click()
  await page.keyboard.press('Control+Enter')
  await expect(page.getByRole('alert')).toBeVisible()
  await expect(target).toHaveAttribute('aria-pressed','true')
  await page.keyboard.down('Enter')
  await page.keyboard.down('Enter')
  await page.keyboard.up('Enter')
  await expect(hand).toHaveAttribute('aria-pressed','false')
  expect(sent.map(s => s.actionId)).toEqual(['end','attack'])
})

test('card distribution confirms once, binds each card to its latest choice and pauses on a different occurrence', async ({page}) => {
  const batch = (scope:string, ids:number[]) => prompt(ids.map(id => choice('give-' + id,[id],{
    'distribution-scope':scope, 'distribution-target':'seat:1', 'distribution-label':'交给二号位', 'distribution-limit':'3',
  },[1])))
  const sent = await show(page,batch('a',[1,2,3]),input =>
    input.actionId === 'choice:give-1' ? batch('a',[2,3]) : batch('b',[3]))
  await page.getByRole('button',{name:'全选',exact:true}).click()
  await page.locator('.station .face').click()
  await page.getByRole('button',{name:'确认分配'}).click()
  await expect(page.locator('.arranging .hint')).toContainText('已选 0 / 1')
  expect(sent.map(s => [s.actionId,s.expectedRevision,s.promptId])).toEqual([
    ['choice:give-1',15,11],['choice:give-2',16,12],
  ])
})

test('native payment keeps count restrictions, then resolves to the current finish command', async ({page}) => {
  const batch = (prior:number[]) => {
    const role = (roleName:string) => ({
      'owned-selection-frame':'8','owned-selection-stage':'cost','owned-selection-role':roleName,
      'owned-selection-counts': ['2,3','1,2','0,1'][prior.length],
      'owned-selection-selected':prior.join(','),
    })
    const choices = [1,2,3].filter(id => !prior.includes(id)).map(id => choice('card-' + id,[id],role('pick')))
    if (prior.length === 2) choices.push(choice('done',[],role('finish')))
    const view = prompt(choices)
    view.game!.pendingDecision!.minimumCardCount = Math.max(2-prior.length,0)
    view.game!.pendingDecision!.requiredCardCount = 3-prior.length
    return view
  }
  const sent = await show(page,batch([]),input => input.actionId === 'choice:card-1' ? batch([1])
    : input.actionId === 'choice:card-2' ? batch([1,2]) : normal())
  const commit = page.getByRole('button',{name:'确认选牌'})
  await page.keyboard.press('1')
  await expect(commit).toBeDisabled()
  await page.keyboard.press('2')
  await expect(commit).toBeEnabled()
  expect(sent).toHaveLength(0)
  await commit.click()
  await expect(page.locator('.decision')).toHaveAttribute('data-prompt','PlayCard')
  expect(sent.map(s => s.actionId)).toEqual(['choice:card-1','choice:card-2','choice:done'])
})

test('an opaque target stays face-down even if a physical hand card is present in the fixture', async ({page}) => {
  const view = prompt([choice('opaque',[],{'hand-slot':'0',kind:'Slash'},[1])])
  view.game!.players[1].hand = [view.game!.players[0].hand[0]]
  const sent = await show(page,view,normal)
  await expect(page.locator('.action-options .sealed-card')).toHaveCount(1)
  await expect(page.locator('.action-options img')).toHaveCount(0)
  await page.locator('.action-options button').first().click()
  await expect(page.locator('.decision')).toHaveAttribute('data-prompt','PlayCard')
  expect(sent[0].cardIds).toEqual([])
})
