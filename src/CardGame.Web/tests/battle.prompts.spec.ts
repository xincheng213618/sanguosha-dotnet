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

function revealHand() {
  const cards = [
    {...card(1,'Peach','Heart'),displayName:'桃',rank:4,rankText:'4'},
    {...card(2,'Peach','Heart'),displayName:'桃',rank:7,rankText:'7'},
    {...card(3,'Dodge','Diamond'),displayName:'闪',rank:7,rankText:'7'},
    {...card(4,'Slash','Club'),displayName:'杀',rank:10,rankText:'10'},
    {...card(5,'FiveGrains','Heart'),displayName:'五谷丰登',rank:4,rankText:'4'},
    {...card(6,'Dodge','Diamond'),displayName:'闪',rank:11,rankText:'J'},
    {...card(7,'Slash','Club'),displayName:'杀',rank:5,rankText:'5'},
  ]
  const view = room(cards.map(c => action('choice:reveal-' + c.id,'Choice',[c.id],[],
    {label:'展示【' + c.displayName + '】（' + c.rankText + '）'})), 'FireAttackReveal')
  const game = view.game!
  Object.assign(view.room,{modeName:'山前战场',modeId:'identity:classic-8',capacity:2})
  Object.assign(game,{currentSeat:1,turnNumber:2})
  Object.assign(game.players[0],{generalId:'classic:liu-bei',generalName:'刘备',portraitKey:'liu-bei',hand:cards,
    equipment:[], handCount:7, handLimit:4, teamId:'team:shanhe-player',isTeamRevealed:true, factionId:'shu',
    skills:['仁德','激将','煮酒'].map((name,i)=>({name,id:'skill-' + i,description:'技能说明'}))})
  Object.assign(game.players[1],{generalId:'classic:zuo-ci',generalName:'左慈',portraitKey:'zuo-ci',hp:3,maxHp:3,
    equipment:[], handCount:5, handLimit:3, teamId:'team:shanhe-enemy',isTeamRevealed:true, factionId:'qun'})
  Object.assign(game.pendingDecision!,{sourceSeat:1,targetSeat:0,validCardIds:cards.map(c=>c.id),
    prompt:'敌军 · 左慈 对你使用了【火攻】，请选择一张手牌展示。'})
  view.cues = [{sequence:1,revision:15,kind:'Card',sourceSeat:1,targetSeats:[0],actorName:'左慈',label:'火攻',
    nature:'Fire',cardKind:'FireAttack',publicCard:{...card(80,'FireAttack','Heart'),displayName:'火攻'}}]
  return view
}

test('火攻直接选手牌，七张牌只有一组展示和取消，选中后可换牌',async ({page})=>{
  const sent = await show(page,revealHand(),normal)
  const confirm = page.getByRole('button',{name:'展示',exact:true})
  const control = page.locator('.decision')
  await expect(control.locator('.action-options,.available-materials')).toHaveCount(0)
  await expect(control.locator('button')).toHaveCount(2)
  await expect(confirm).toBeDisabled()
  await expect(page.locator('.hand-card.playable')).toHaveCount(7)
  for (const [width,height] of [[1332,993],[1320,790],[812,375],[390,844]]) {
    await page.setViewportSize({width,height})
    const enemy = (await page.locator('.station .face').boundingBox())!
    const play = (await page.locator('.played .card-face').boundingBox())!
    const buttons = (await control.boundingBox())!
    expect(play.y).toBeGreaterThanOrEqual(enemy.y+enemy.height)
    expect(play.y+play.height).toBeLessThanOrEqual(buttons.y+1)
    await expect(confirm).toBeInViewport()
    await expect(page.locator('.self .face')).toBeInViewport({ratio:.98})
  }
  const pick = async (id:number)=>page.locator('[data-card-id="' + id + '"]').click({position:{x:10,y:26}})
  await pick(1)
  await expect(confirm).toBeEnabled()
  await page.getByRole('button',{name:'取消',exact:true}).click()
  await expect(confirm).toBeDisabled()
  await pick(1)
  await pick(2)
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(1)
  await expect(page.locator('[data-card-id="2"]')).toHaveAttribute('aria-pressed','true')
  expect(sent).toEqual([])
  await confirm.click()
  await expect.poll(()=>sent.map(a=>[a.actionId,a.cardIds])).toEqual([['choice:reveal-2',[]]])
})

test('火攻展示后看原牌和一张公开牌，自己的弃牌仍从手里选',async ({page})=>{
  const view = revealHand()
  const shown = {...card(98,'Slash','Club'),displayName:'杀',rank:10,rankText:'10'}
  view.actions = [action('choice:pay','Choice',[7],[],{label:'弃置【杀】'}),
    action('choice:pass','Choice',[],[],{isDecline:true,label:'不弃置'})]
  const game = view.game!
  Object.assign(game,{currentSeat:0,publicRevealedCards:[shown]})
  Object.assign(game.pendingDecision!,{kind:'FireAttackDiscard',prompt:'弃置一张梅花手牌',sourceSeat:0,targetSeat:1,validCardIds:[7]})
  Object.assign(view.cues[0],{sourceSeat:0,actorName:'刘备',targetSeats:[1]})
  view.cues.push({sequence:2,revision:15,kind:'PublicReveal',sourceSeat:1,targetSeats:[],
    actorName:'左慈',label:'展示【杀】',nature:'Normal',cardKind:'Slash',publicCard:shown})
  const sent = await show(page,view,normal)
  await expect(page.locator('.reference-cards,.available-materials,.action-options')).toHaveCount(0)
  await expect(page.locator('.played-by')).toHaveText(['刘备 · 使用','左慈 · 展示'])
  await expect(page.locator('.center-plays [data-fx-center] .card-face')).toHaveAttribute('data-kind','Slash')
  for (const [width,height] of [[1320,790],[812,375],[390,844]]) {
    await page.setViewportSize({width,height})
    const row = (await page.locator('.center-plays').boundingBox())!
    expect(row.x).toBeGreaterThanOrEqual(0)
    expect(row.x+row.width).toBeLessThanOrEqual(width)
    expect(row.y+row.height).toBeLessThanOrEqual((await page.locator('.decision').boundingBox())!.y+1)
  }
  await page.locator('.hand-card.playable').click()
  await expect(page.locator('.decision .hint')).toContainText('弃置【杀】')
  await page.getByRole('button',{name:'确定',exact:true}).click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:pay'])
})

test('火攻的展示代替弃置与同色弃装备均按当次提示确认，不重复列牌',async ({page})=>{
  function payment(reveal:boolean) {
    const id = reveal ? 4 : 5
    const view = room([action('choice:pay','Choice',[id],[],{label:reveal?'展示【诸葛连弩】':'弃置【八卦阵】'}),
      action('choice:pass','Choice',[],[],{isDecline:true,label:'放弃伤害'})],'FireAttackDiscard')
    Object.assign(view.game!.pendingDecision!,{
      prompt:reveal?'请选择一张同花色手牌展示。':'请弃置一张同色的手牌或装备牌。',validCardIds:[id],
      choices:[choice('pay',[id],{response:'fire-attack-discard',action:reveal?'discard-same-suit':'discard-same-color'}),
        choice('pass',[],{response:'fire-attack-skip',action:'skip-fire-attack'})],
    })
    return view
  }
  const sent = await show(page,payment(true),()=>payment(false))
  const decision = page.locator('.decision')
  await page.locator('.hand-card.playable').click()
  await expect(decision).toContainText('展示【诸葛连弩】')
  await expect(decision).not.toContainText('弃置')
  await decision.getByRole('button',{name:'确定',exact:true}).click()
  await expect(decision).toContainText('同色的手牌或装备牌')
  await expect(decision.locator('.available-materials,.action-options')).toHaveCount(0)
  await page.locator('.gear-slot[data-equipment-id="5"]').click()
  await expect(decision).toContainText('弃置【八卦阵】')
  await decision.getByRole('button',{name:'确定',exact:true}).click()
  await expect.poll(()=>sent.map(s=>[s.promptId,s.actionId])).toEqual([[11,'choice:pay'],[12,'choice:pay']])
})

test('同一张杀对左慈只确认普通杀，先选壮魄才转决斗',async ({page})=>{
  const duel = () => {
    const skillId = 'anniversary:zhuangpo'
    const view = room([action('play:7','Duel',[1],[1],{skillId,playedCardKind:'Duel',label:'【壮魄】当【决斗】对 敌军 · 左慈 使用'}),
      action('play:0','Slash',[1],[1],{label:'对 敌军 · 左慈 使用【杀】'}),action('end','EndPlay')])
    const [me,enemy] = view.game!.players
    me.generalName = '神许褚'
    me.skills = [{name:'壮魄',id:skillId,description:'技能说明'}]
    me.hand[0] = {...card(1,'Slash'),rank:8,rankText:'8',displayName:'杀'}
    me.hand.push(card(12,'Slash','Club'),card(13,'Dodge','Diamond'))
    me.handCount = me.hand.length
    enemy.generalName = '左慈'
    return view
  }
  const sent = await show(page,duel(),duel)
  const slash = page.locator('[data-card-id="1"]')
  const target = page.locator('[data-fx-seat="1"] > .face')
  const skill = page.getByRole('button',{name:'壮魄',exact:true})
  const choose = page.getByRole('button',{name:'确定',exact:true})
  const cancel = page.getByRole('button',{name:'取消',exact:true})
  const end = page.getByRole('button',{name:'结束出牌'})
  const decision = page.locator('.decision')
  await slash.click()
  await expect(choose).toBeEnabled()
  await expect(skill).toHaveAttribute('aria-pressed','false')
  await expect(decision).toContainText('对 敌军 · 左慈 使用【杀】')
  await expect(decision).not.toContainText(/具体操作|壮魄|决斗/)
  await expect(decision.locator('.action-options')).toHaveCount(0)
  await target.click()
  await expect(choose).toBeDisabled()
  await target.click()
  await expect(choose).toBeEnabled()
  await skill.click()
  await expect(slash).toHaveAttribute('aria-pressed','false')
  await expect(skill).toHaveAttribute('aria-pressed','true')
  await expect(end).toHaveCount(0)
  await expect(choose).toBeDisabled()
  await slash.click()
  await expect(decision).toContainText('决斗')
  await expect(choose).toBeEnabled()
  const ribbon = slash.locator('.as-card')
  await expect(ribbon).toHaveText('决斗')
  for (const [width,height] of [[320,568],[390,844],[1440,865]]) {
    await page.setViewportSize({width,height})
    const inset = await ribbon.evaluate(node => {
      const range = document.createRange()
      range.selectNodeContents(node)
      return node.closest('button')!.getBoundingClientRect().right - range.getBoundingClientRect().right
    })
    expect(inset).toBeGreaterThanOrEqual(-.5)
  }
  await cancel.click()
  await expect(end).toBeEnabled()
  await expect(skill).toHaveAttribute('aria-pressed','false')
  expect(sent).toEqual([])
  await slash.click()
  await choose.click()
  await expect(choose).toBeDisabled()
  await skill.click()
  await slash.click()
  await choose.click()
  await expect.poll(()=>sent.map(s=>[s.actionId,s.cardIds,s.targetSeats])).toEqual([['play:0',[],[]],['play:7',[],[]]])
})

test('谋武圣标记选人仅在确定时提交，跳过仍能从技能栏转杀',async ({page})=>{
  const skillId = 'mou-mobile:wusheng'
  const mark = (select=false) => {
    const pair = (id:string) => choice(id,[],{'binding-id':'focus','skill-instance-id':'template:primary:'+skillId,
      'program-action':id,'skill-id':skillId})
    const view = prompt(select ? [choice('mark',[],{'program-action':'select-target','frame-id':'42',
      'target-kind':'OtherLivingNonLord'},[1])] : [pair('activate'),pair('skip')])
    const pending = view.game!.pendingDecision!
    pending.skillPrompt = {name:'武圣',skillId,title:'武圣',instructions:'长篇技能介绍'}
    pending.prompt = '是否发动【武圣】？'
    view.game!.players[0].skills = [{id:skillId,name:'武圣',description:'长篇技能介绍'}]
    return view
  }
  const play = () => {
    const view = normal()
    view.actions.push(action('play:9','Slash',[2],[1],{playedCardKind:'Slash',skillId,label:'武圣当杀'}))
    view.game!.players[0].skills = mark().game!.players[0].skills
    return view
  }
  const sent = await show(page,mark(),i=>i.actionId === 'choice:activate' ? mark(true) :
    i.actionId === 'choice:mark' ? mark() : play())
  const use = page.getByRole('button',{name:'武圣',exact:true})
  const pick = page.getByRole('button',{name:'确定',exact:true})
  const cancel = page.getByRole('button',{name:'取消',exact:true})
  const promptArea = page.locator('.decision')
  await expect(promptArea).not.toContainText(/长篇技能介绍|是否发动/)
  await expect(use).toHaveAttribute('aria-pressed','true')
  await expect(pick).toBeDisabled()
  await page.locator('[data-fx-seat="1"] > .face').click()
  await expect(pick).toBeEnabled()
  expect(sent).toEqual([])
  await pick.click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:activate','choice:mark'])
  await expect(pick).toBeDisabled()
  await cancel.click()
  await expect(use).toHaveAttribute('aria-pressed','false')
  await use.click()
  await expect(promptArea).not.toContainText(/是否发动|结束/)
  const second = page.locator('.hand-card[data-card-id="2"]')
  await expect(second).toHaveClass(/playable/)
  await second.click()
  await pick.click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:activate','choice:mark','choice:skip','play:9'])
})

test('响应时取消武圣只撤回选牌，仍可打出手里的杀',async ({page})=>{
  const skillId = 'classic:wusheng'
  const view = room([action('choice:normal','Choice',[1]),action('choice:as','Choice',[2],[],{skillId,playedCardKind:'Slash'}),
    action('choice:pass','Choice',[],[],{isDecline:true,label:'放弃打出杀'})],'RespondSlash')
  view.game!.pendingDecision!.choices = [choice('normal',[1],{}),choice('as',[2],{'conversion-skill-id':skillId}),choice('pass',[],{})]
  view.game!.players[0].skills = [{id:skillId,name:'武圣',description:'长篇说明'}]
  const sent = await show(page,view,normal)
  await page.getByRole('button',{name:'武圣',exact:true}).click()
  await page.locator('.hand-card[data-card-id="2"]').click()
  await expect(page.getByRole('button',{name:'放弃打出杀'})).toHaveCount(0)
  await page.getByRole('button',{name:'取消',exact:true}).click()
  await expect(page.getByRole('button',{name:'放弃打出杀'})).toBeEnabled()
  expect(sent).toEqual([])
  await page.locator('.hand-card[data-card-id="1"]').click()
  await page.locator('.decision button.primary').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:normal'])
})

function slashResponse(incomingCard:'Duel'|'BarbarianAssault',weaponCost=false) {
  const skillId = weaponCost ? 'classic:wusheng' : 'classic:longdan'
  const choices = [
    choice('normal',[1],{response:'slash'}),
    choice('as',[weaponCost ? 5 : 2],{response:'slash','conversion-skill-id':skillId}),
    ...[[1,3],[2,3],[3,4]].map(pair=>choice('pair-'+pair.join('-'),pair,
      {response:'zhangba-slash',equipment:'ZhangbaSerpentSpear','response-card-kind':'Slash'})),
    choice('pass',[],{response:'take-damage'}),
  ]
  const view = room(choices.map(c=>action('choice:'+c.id.value,'Choice',c.cards,c.targets,{
    label:c.id.value==='pass'?'放弃打出杀':c.label, isDecline:c.id.value==='pass',
    skillId:c.parameters['conversion-skill-id'],playedCardKind:c.cards.length ? 'Slash' : undefined,
  })),'RespondSlash')
  Object.assign(view.game!.pendingDecision!,{incomingCard,requiredCardKind:'Slash',choices,sourceSeat:1,
    prompt:incomingCard==='Duel'?'是否打出【杀】继续应战【决斗】？':'是否打出【杀】响应【南蛮入侵】？'})
  const me=view.game!.players[0]
  me.hand[2]=card(3,'Peach')
  me.equipment=[{...card(5,'ZhangbaSerpentSpear',weaponCost ? 'Heart' : 'Spade'),displayName:'丈八蛇矛'}]
  me.skills=[{id:skillId,name:weaponCost ? '武圣' : '龙胆',description:'当杀打出'}]
  return view
}

test('决斗、南蛮分别点杀、龙胆或丈八，武器只允许服务端给出的两张手牌组合',async ({page})=>{
  const sent=await show(page,slashResponse('Duel'),()=>slashResponse('BarbarianAssault'))
  const gear=page.locator('.gear-slot[data-equipment-id="5"]')
  const confirm=page.locator('.decision button.primary')
  const hand=page.locator('.hand-card')
  await expect(page.locator('.hand-card.playable')).toHaveCount(1)
  await expect(page.locator('.decision .action-options,.decision .available-materials')).toHaveCount(0)
  await hand.first().click()
  await confirm.click()
  await expect(page.locator('.decision .hint')).toContainText('南蛮入侵')
  await page.getByRole('button',{name:'龙胆',exact:true}).click()
  await expect(page.locator('.hand-card.playable')).toHaveCount(1)
  await hand.nth(1).click()
  await confirm.click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:normal','choice:as'])
  await hand.first().click()
  await gear.click()
  await expect(hand.first()).toHaveAttribute('aria-pressed','false')
  await expect(gear).toHaveAttribute('aria-pressed','true')
  await hand.first().click()
  await page.keyboard.press('2')
  await expect(confirm).toBeDisabled()
  await expect(page.locator('.hand-card.playable')).toHaveCount(2)
  await page.getByRole('button',{name:'取消',exact:true}).click()
  await expect(gear).toHaveAttribute('aria-pressed','false')
  await expect(page.locator('.hand-card.playable')).toHaveCount(1)
  expect(sent).toHaveLength(2)
  await gear.click()
  await hand.nth(3).click()
  await hand.nth(2).click()
  await expect(page.locator('.decision button')).toHaveText(['确定','取消'])
  await confirm.click()
  await expect.poll(()=>sent.map(s=>[s.promptId,s.actionId,s.cardIds,s.targetSeats])).toEqual([
    [11,'choice:normal',[],[]],[12,'choice:as',[],[]],[13,'choice:pair-3-4',[],[]],
  ])
})

test('响应中选武圣后点装备优先支付装备，撤回后可改用丈八',async ({page})=>{
  const sent=await show(page,slashResponse('Duel',true),normal)
  const gear=page.locator('.gear-slot[data-equipment-id="5"]')
  const skill=page.getByRole('button',{name:'武圣',exact:true})
  await skill.click()
  await gear.click()
  await expect(page.locator('.decision button.primary')).toBeEnabled()
  await page.keyboard.press('Escape')
  await gear.click()
  await expect(page.locator('.decision .hint')).toContainText('丈八蛇矛')
  await expect(page.locator('.decision button.primary')).toBeDisabled()
  await gear.click()
  await expect(gear).toHaveAttribute('aria-pressed','false')
  await skill.click()
  await gear.click()
  await page.locator('.decision button.primary').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:as'])
})

test('朱雀羽扇先确认杀和目标，再选择是否发动，撤销不提前提交',async ({page})=>{
  const pair = () => {
    const view = room([action('normal','Slash',[1],[1],{label:'普通杀'}),
      action('fan','Slash',[1],[1],{playedCardKind:'FireSlash',label:'朱雀羽扇火杀'}),action('end','EndPlay')])
    view.game!.players[0].equipment = [card(55,'ZhuqueFan')]
    return view
  }
  const sent = await show(page,pair(),pair)
  const attack = page.locator('.hand-card').first()
  const decision = page.locator('.decision')
  await attack.click()
  await expect(decision.locator('.action-options')).toHaveCount(0)
  await decision.getByRole('button',{name:'确定',exact:true}).click()
  await expect(decision).toHaveAttribute('data-prompt','ZhuqueFan')
  await expect(decision.locator('button')).toHaveCount(2)
  await page.keyboard.press('Escape')
  await expect(attack).toHaveAttribute('aria-pressed','false')
  expect(sent).toEqual([])
  for (const [button,id] of [['发动','fan'],['不发动','normal']]) {
    await page.keyboard.press('1')
    await page.keyboard.press('Enter')
    await expect(decision).toContainText('是否发动【朱雀羽扇】')
    await decision.getByRole('button',{name:button,exact:true}).click()
    await expect.poll(()=>sent.at(-1)?.actionId).toBe(id)
    await expect(attack).toHaveAttribute('aria-pressed','false')
  }
  expect(sent.map(s=>s.actionId)).toEqual(['fan','normal'])
})

test('寒冰剑只在发动后显示合法区域，弃置装备后按新提示再拆一张',async ({page})=>{
  const start = prompt([choice('yes',[],{action:'ice-sword-activate'}),choice('no',[],{action:'ice-sword-damage'})])
  Object.assign(start.game!.pendingDecision!,{kind:'IceSword',skillPrompt:undefined,prompt:'是否发动【寒冰剑】？'})
  const take = prompt([choice('slot',[],{action:'ice-sword-discard','slot-index':'0','target-zone':'hand'},[1]),
    choice('gear',[7],{action:'ice-sword-discard','target-zone':'equipment'},[1])])
  Object.assign(take.game!.pendingDecision!,{kind:'IceSword',skillPrompt:undefined,prompt:'请选择弃置的第一张牌。'})
  take.game!.players[1].judgment = [card(8,'Indulgence')]
  const second = prompt([choice('slot2',[],{action:'ice-sword-discard','slot-index':'1','target-zone':'hand','pick-index':'2'},[1])])
  Object.assign(second.game!.pendingDecision!,{kind:'IceSword',skillPrompt:undefined,prompt:'请继续弃置第二张牌。'})
  second.game!.players[1].equipment = []
  const sent = await show(page,start,i=>i.actionId === 'choice:yes' ? take : i.actionId === 'choice:gear' ? second : normal())
  const central = page.locator('.decision')
  await expect(central.locator('.action-options,.available-materials')).toHaveCount(0)
  await expect(central.locator('.actions button')).toHaveText(['发动','不发动'])
  await central.getByRole('button',{name:'发动',exact:true}).click()
  await expect(central.locator('.action-options .concealed-card')).toHaveCount(1)
  await expect(central.locator('.action-options .card-face[data-kind=Dilu]')).toBeVisible()
  await expect(central.locator('.target-zone > b')).toHaveText(['手牌区','装备区'])
  await expect(central.locator('.actions,[data-kind=Indulgence]')).toHaveCount(0)
  await expect(central.locator('.available-materials')).toHaveCount(0)
  await central.locator('.action-options .card-face[data-kind=Dilu]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:yes','choice:gear'])
  await expect(central.locator('.target-zone > b')).toHaveText(['手牌区'])
  await expect(central.getByRole('status')).toContainText('第二张牌')
  await central.locator('[data-hand-slot="1"]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:yes','choice:gear','choice:slot2'])
  expect(sent.map(s=>s.promptId)).toEqual([11,12,13])
  expect(sent.every(i=>i.targetHandSlot===undefined)).toBe(true)
})

test('奇袭转换拆只在选技能和牌后打开目标牌区，点装备直接弃置',async ({page})=>{
  const skillId = 'classic:qixi'
  const converted = {skillId,playedCardKind:'Dismantlement'}
  const view = room([action('slash','Slash',[1],[1]),action('hidden','Dismantlement',[1],[1],converted),
    action('horse','Dismantlement',[1],[1],{...converted,targetCardId:7}),action('end','EndPlay')])
  view.game!.players[0].skills = [{name:'奇袭',id:skillId,description:'转换为过河拆桥'}]
  const sent = await show(page,view,()=>normal())
  await page.keyboard.press('1')
  const picker = page.locator('.target-card-picker')
  await expect(picker).toHaveCount(0)
  await expect(page.locator('.decision .actions .primary')).toBeEnabled()
  await page.getByRole('button',{name:'奇袭',exact:true}).click()
  await page.keyboard.press('1')
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区','装备区'])
  await picker.locator('[data-kind=Dilu]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['horse'])
})

test('额外过拆分区选判定牌，不把结束选项画成牌背',async ({page})=>{
  function extra(judgment:boolean) {
    const slot = (index:number) => ({action:'target-card-slot','slot-index':String(index)})
    const view = prompt([
      choice('back',[],slot(0),[1]),
      ...(judgment ? [choice('delay',[8],slot(1),[1])] : []),
      choice('end',[],{...slot(judgment ? 2 : 1),decline:'true'},[1]),
    ])
    view.actions.at(-1)!.isDecline = true
    Object.assign(view.game!.pendingDecision!,{kind:'SelectTargetCard',incomingCard:'Dismantlement',targetSeat:1,skillPrompt:undefined})
    Object.assign(view.game!.players[1],{handCount:1,judgment:judgment ? [card(8,'Indulgence')] : []})
    return view
  }
  const sent = await show(page,extra(true),i=>i.actionId === 'choice:delay' ? extra(false) : normal())
  const picker = page.locator('.target-card-picker')
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区','判定区'])
  await expect(picker.locator('.sealed-card')).toHaveCount(1)
  await picker.locator('[data-kind=Indulgence]').click()
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区'])
  await picker.getByRole('button',{name:'结束额外弃置'}).click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:delay','choice:end'])
})

test('过拆等待响应期间目标手牌已变动，重选只提交新提示的牌位',async ({page})=>{
  const view = room([action('destroy','Dismantlement',[1],[1])])
  view.game!.players[0].hand[0] = card(1,'Dismantlement')
  const next = prompt([0,1,2].map(slot => choice('new-' + slot,[],
    {action:'target-card-slot','slot-index':String(slot)},[1])))
  Object.assign(next.game!.pendingDecision!,{kind:'SelectTargetCard',incomingCard:'Dismantlement',
    targetSeat:1,targetHandChanged:true,skillPrompt:undefined})
  next.game!.players[1].handCount = 3
  const sent = await show(page,view,i=>i.actionId === 'destroy' ? next : normal())
  const picker = page.locator('.target-card-picker')
  await page.keyboard.press('1')
  await expect(picker.getByRole('status')).not.toContainText('手牌已变动')
  await picker.locator('[data-hand-slot="3"]').click()
  await expect(picker.getByRole('status')).toContainText('手牌已变动，请重选')
  await expect(picker.locator('.sealed-card')).toHaveCount(3)
  await picker.locator('[data-hand-slot="0"]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['destroy','choice:new-0'])
  expect(sent[0].targetHandSlot).toBe(3)
  expect(sent[1].targetHandSlot).toBeUndefined()
})

test('可看手牌的战法等到锦囊生效后仅按本次明确授权显示牌面',async ({page})=>{
  const view = room([action('inspect','Snatch',[1],[1],{deferTargetHand:true}),action('gear','Snatch',[1],[1],{targetCardId:7})])
  view.game!.players[0].hand[0] = card(1,'Snatch')
  view.game!.privateRevealedCards = [card(91,'Slash')]
  const next = prompt([
    choice('hidden',[],{action:'target-card-slot','slot-index':'0'},[1]),
    choice('revealed',[],{action:'target-card-slot','slot-index':'1','visible-target-hand-card-id':'92'},[1]),
    choice('public',[],{action:'target-card-slot','slot-index':'2','visible-target-hand-card-id':'93'},[1]),
  ])
  Object.assign(next.game!.pendingDecision!,{kind:'SelectTargetCard',incomingCard:'Snatch',targetSeat:1,skillPrompt:undefined})
  next.game!.privateRevealedCards = [card(91,'Slash'),card(92,'Dodge')]
  next.game!.players[1].hand = [card(91,'Slash'),card(93,'Peach')]
  const sent = await show(page,view,i=>i.actionId === 'inspect' ? next : normal())
  await page.keyboard.press('1')
  const picker = page.locator('.target-card-picker')
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区','装备区'])
  await expect(picker.locator('.sealed-card,[data-kind=Slash]')).toHaveCount(0)
  await picker.getByRole('button',{name:'查看手牌'}).click()
  await expect(picker.locator('.sealed-card')).toHaveCount(1)
  await expect(picker.locator('[data-kind=Slash]')).toHaveCount(0)
  await expect(picker.locator('[data-kind=Peach]')).toHaveCount(1)
  await picker.locator('[data-kind=Dodge]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['inspect','choice:revealed'])
  expect(sent.every(i=>i.targetHandSlot===undefined)).toBe(true)
})

function takePair(index:number,frame='42') {
  const slot = (zone:string,i:number)=>({'program-action':'take-other-card','card-owner-seat':'1','source-zone':zone,
    'selection-count':'2','selection-index':String(index),'frame-id':frame,'slot-index':String(i)})
  const view = prompt([
    ...(!index ? [choice('gear',[7],slot('Equipment',0))] : []),
    choice('first-'+index,[],slot('Hand',0)),
    choice('second-'+index,[],slot('Hand',1)),
  ])
  view.game!.pendingDecision!.targetSeat = 1
  return view
}

test('多拿可重选，确认后只按同一帧剩余的合法牌位取得第二张',async ({page})=>{
  const sent = await show(page,takePair(0),i=>i.actionId==='choice:gear' ? takePair(1) : normal())
  const picker = page.locator('.target-card-picker')
  const ok = picker.getByRole('button',{name:'确定'})
  await picker.locator('[data-hand-slot="0"]').click()
  await expect(ok).toBeDisabled()
  await picker.getByRole('button',{name:'重置'}).click()
  await expect(picker.locator('button[aria-pressed=true]')).toHaveCount(0)
  await picker.locator('[data-kind=Dilu]').click()
  await picker.locator('[data-hand-slot="1"]').click()
  await expect(ok).toBeEnabled()
  await expect(picker.locator('[data-hand-slot="0"]')).toBeDisabled()
  expect(sent).toEqual([])
  await ok.click()
  await expect.poll(()=>sent.map(s=>[s.actionId,s.promptId])).toEqual([['choice:gear',11],['choice:second-1',12]])
  await expect(picker).toHaveCount(0)
})

test('多拿中断后按新提示重新选牌，不提交跨帧的旧选择',async ({page})=>{
  const sent = await show(page,takePair(0),i=>i.actionId==='choice:gear' ? takePair(1,'43') : normal())
  const picker = page.locator('.target-card-picker')
  await picker.locator('[data-kind=Dilu]').click()
  await picker.locator('[data-hand-slot="1"]').click()
  await picker.getByRole('button',{name:'确定'}).click()
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区'])
  await expect(picker.locator('.actions')).toHaveCount(0)
  await picker.locator('[data-hand-slot="0"]').click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['choice:gear','choice:first-1'])
})

test('技能栏前三项单列，四至六项双列靠底排列，无费用技能从原位直接发动',async ({page})=>{
  const data = (count:number) => {
    const next = normal()
    const me = next.game!.players[0]
    me.generalName = '挑战者'
    me.skills = Array.from({length:count},(_,i)=>({
      name:i === count-1 ? '煮酒' : '技' + (i+1),id:'rail-' + i,description:'技能说明',tags:i === count-1 ? 'None' : 'Locked',
    }))
    next.actions.push(action('brew-' + count,'UseProgramSkill',[],[],{skillId:me.skills[count-1].id!,label:'发动【煮酒】'}))
    return next
  }
  const counts = [1,2,3,4,5,6]
  let step = 0
  const sent = await show(page,data(counts[step]),()=>++step === counts.length ? normal() : data(counts[step]))
  for (const count of counts) {
    const buttons = page.locator('.skill-rail button')
    await expect(buttons).toHaveCount(count)
    await expect(page.locator('.action-options')).toHaveCount(0)
    const positions = await buttons.evaluateAll(els=>els.map(el=>{
      const {x,y,bottom,right} = el.getBoundingClientRect()
      return {x,y,bottom,right}
    }))
    expect(new Set(positions.map(p=>p.x)).size).toBe(count <= 3 ? 1 : 2)
    expect(new Set(positions.map(p=>p.y)).size).toBe(count <= 3 ? count : Math.ceil(count/2))
    if (count === 3) expect(positions[2].x).toBe(positions[1].x)
    if (count === 5) expect(positions[0].x).toBe(positions[4].x)
    expect(positions.at(-1)!.right).toBe(Math.max(...positions.map(p=>p.right)))
    const portrait = (await page.locator('.self').boundingBox())!
    const hand = (await page.locator('.hand-card').first().boundingBox())!
    const gear = (await page.locator('.gear').boundingBox())!
    expect(gear.x + gear.width).toBeLessThanOrEqual(hand.x)
    expect(hand.x-gear.x-gear.width).toBeLessThan(20)
    expect(positions.at(-1)!.right).toBeLessThanOrEqual(portrait.x)
    expect(Math.abs(positions.at(-1)!.bottom - portrait.y - portrait.height)).toBeLessThan(14)
    await page.getByRole('button',{name:'煮酒',exact:true}).click()
    await expect.poll(()=>sent.length).toBe(counts.indexOf(count)+1)
  }
  expect(sent.map(i=>i.actionId)).toEqual(['brew-1','brew-2','brew-3','brew-4','brew-5','brew-6'])
})

test('主动技能先点技能栏再选手牌和装备，贯石斧从下方选足两张',async ({page})=>{
  const skill = {id:'boundary:zhiheng',name:'制衡',description:'弃置任意张牌'}
  const view = room([action('skill','UseProgramSkill',[],[],{
    skillId:skill.id, label:'发动【制衡】', minCards:1,maxCards:3,cardIds:[1,3,5],
  }),action('end','EndPlay')])
  view.game!.players[0].skills=[skill]
  const axe = room([action('choice:a','Choice',[1,5],[],{label:'弃置两张牌'}),
    action('choice:b','Choice',[2,3],[],{label:'弃置两张牌'}),
    action('choice:skip','Choice',[],[],{isDecline:true,label:'不发动'})],'StoneAxe')
  const sent = await show(page,view,i=>i.actionId === 'skill' ? axe : normal())
  await expect(page.locator('.decision .action-options')).toHaveCount(0)
  await expect(page.locator('.hand-card.playable')).toHaveCount(0)
  await page.getByRole('button',{name:'制衡',exact:true}).click()
  const button = page.getByRole('button',{name:'发动制衡'})
  await expect(button).toBeDisabled()
  await expect(page.locator('.available-materials')).toHaveCount(0)
  await page.locator('.gear button').click()
  await expect(page.locator('.gear button')).toHaveAttribute('aria-pressed','true')
  await page.locator('[data-card-id="1"]').click()
  await expect(button).toBeEnabled()
  expect(sent).toHaveLength(0)
  await button.click()
  await expect(page.locator('.decision')).toHaveAttribute('data-prompt','StoneAxe')
  expect(sent[0].cardIds).toEqual([5,1])
  await expect(page.locator('.action-options,.available-materials')).toHaveCount(0)
  await page.locator('[data-card-id="1"]').click()
  await expect(page.locator('.decision .primary')).toBeDisabled()
  await page.locator('.gear button').click()
  await expect(page.locator('.decision .primary')).toBeEnabled()
  expect(sent).toHaveLength(1)
  await page.locator('.decision .primary').click()
  await expect.poll(()=>sent.map(i=>i.actionId)).toEqual(['skill','choice:a'])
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
  await expect(page.getByRole('group',{name:'我的战法'}).locator('button')).toHaveCount(2)
  await expect(page.locator('.skill-rail button')).toHaveCount(0)
  await page.getByRole('button',{name:'查看战法 勇武'}).click()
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
