import { expect, test, type Page } from '@playwright/test'
import { action, room } from './fixtures'
import { projectDecision } from '../src/game/decision'
import type { PromptChoice, RoomInput, RoomView } from '../src/game/protocol'

function answer(id: string, response: string, label: string, cards: number[] = []): PromptChoice {
  return {id:{value:id},label,description:label,cards,targets:[],parameters:{response},contentIds:[]}
}

function responseView(choices: PromptChoice[]) {
  const view = room(choices.map(c => action('choice:' + c.id.value,'Choice',c.cards,c.targets,{
    label:c.label, isDecline:['take-damage','bagua-skip','faction-defense-decline'].includes(c.parameters.response),
  })),'RespondDodge')
  Object.assign(view.room,{id:'891254',modeId:'wushuang:solo',modeName:'单骑无双',capacity:2,ai:0})
  const game = view.game!
  game.currentSeat = 1
  game.wushuang = {
    seat:0,level:1,experience:0,experienceToNextLevel:0,tokens:2,extraSkillIds:[],tacticIds:[],
    offers:[],purchasedOffers:[],canShop:false,canPreview:true,rerollCost:1,levelUpCost:0,
    remainingMilliseconds:865000,revision:2,firstNormalSeat:0,extraSkillCapacity:2,freeRerolls:0,
    replaceableOriginalSkillIds:[],phase:'Closed',windowId:1,isLocked:false,
  }
  Object.assign(game.pendingDecision!,{choices,validCardIds:[2],sourceSeat:1,requiredCardKind:'Dodge',
    incomingCard:'Slash',prompt:'是否打出【闪】？'})
  return view
}

const dodge = answer('old-card','dodge','打出闪',[2])
const activate = answer('use-armor','bagua','发动八卦阵判定')
const skip = answer('keep-armor','bagua-skip','不发动八卦阵，继续选择是否打出闪')
const hit = answer('hit','take-damage','受到伤害')

function assistView(before:boolean) {
  const dodgeFor = answer('assist-card','faction-defense-dodge','替对手打出【闪】',[2])
  const armor = answer('assist-armor','faction-defense-bagua','替对手判定')
  const decline = answer('assist-pass','faction-defense-decline','不响应')
  for (const choice of [dodgeFor,armor,decline]) choice.targets = [1]
  const v = responseView(before ? [dodgeFor,decline,skip,armor] : [dodgeFor,decline])
  v.game!.players[1].generalName = '张飞'
  Object.assign(v.game!.pendingDecision!,{targetSeat:1,prompt:'是否替张飞打出【闪】？'})
  return v
}

async function connect(page: Page, scenario:'slash'|'assist'|'barrage'|'reveal'='slash') {
  const assist = scenario === 'assist'
  function step(before:boolean) {
    if (assist) return assistView(before)
    const v = responseView(before ? [dodge,hit,skip,activate] : [answer('new-card','dodge','打出闪',[2]),hit])
    if (scenario === 'barrage') {
      delete v.game!.wushuang
      Object.assign(v.room,{modeId:'identity:classic-8',modeName:'山前战场'})
      Object.assign(v.game!.pendingDecision!,{incomingCard:'ArrowBarrage',prompt:'是否打出【闪】响应【万箭齐发】？'})
    }
    if (scenario === 'reveal') {
      delete v.game!.wushuang
      v.actions.push(action('reveal','RevealGeneral',[],[],{label:'亮出主将'}))
    }
    return v
  }
  let view = step(true)
  const sent: RoomInput[] = []
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(id => sessionStorage.setItem('card.seat',JSON.stringify({
    roomId:id,seat:0,token:'d'.repeat(64),
  })),view.room.id)
  const url = '**/api/rooms/' + view.room.id
  await page.route(url,r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route(url + '/input',async r => {
    const input: RoomInput = r.request().postDataJSON()
    sent.push(input)
    const next = step(false)
    next.version = view.version + 1
    next.game!.pendingDecision!.revision = next.game!.revision = input.expectedRevision + 1
    next.game!.pendingDecision!.promptId.value = input.promptId + 1
    view = next
    await r.fulfill({json:{accepted:true,view}})
  })
  await page.goto('/')
  await expect(page.locator('.decision .hint')).toHaveText(assist ? '是否发动【八卦阵】替张飞打出【闪】？' : '是否发动【八卦阵】？')
  return sent
}

test('单骑八卦先询问，跳过判定后才可用新响应中的闪，键盘不能绕过',async ({page}) => {
  const sent = await connect(page)
  const controls = page.locator('.decision')
  await expect(controls.locator('button')).toHaveText(['发动','不发动'])
  await page.keyboard.press('2')
  await page.keyboard.press('Enter')
  await expect(page.locator('.hand-card[aria-pressed=true]')).toHaveCount(0)
  expect(sent).toHaveLength(0)
  await controls.getByRole('button',{name:'不发动'}).click()
  await expect(controls.getByRole('button',{name:'受到伤害'})).toBeVisible()
  await page.locator('.hand-card').nth(1).click()
  await controls.getByRole('button',{name:'确认'}).click()
  await expect.poll(() => sent.map(i => [i.actionId,i.promptId,i.expectedRevision])).toEqual([
    ['choice:keep-armor',11,15],['choice:new-card',12,16],
  ])
})

test('单骑八卦发动只交判定动作，判定失败后仍可放弃响应',async ({page}) => {
  const sent = await connect(page)
  await page.getByRole('button',{name:'发动',exact:true}).click()
  await page.getByRole('button',{name:'受到伤害'}).click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['choice:use-armor','choice:hit'])
  expect(sent[0]).toMatchObject({cardIds:[],targetSeats:[]})
})

test('单骑替他人出闪时先确认八卦，跳过仍可按原求闪对象出牌',async ({page}) => {
  const state = projectDecision(assistView(true)).state
  expect(state.availableCards).toEqual([])
  expect(state.availableTargets).toEqual([])
  expect(state.bagua?.activate.id).toBe('choice:assist-armor')
  const sent = await connect(page,'assist')
  await page.getByRole('button',{name:'不发动',exact:true}).click()
  await expect(page.locator('.decision .hint')).toContainText('替张飞')
  await page.locator('.hand-card').nth(1).click()
  await page.getByRole('button',{name:'确认',exact:true}).click()
  await expect.poll(() => sent.map(i => [i.actionId,i.promptId,i.targetSeats])).toEqual([
    ['choice:keep-armor',11,[]],['choice:assist-card',12,[]],
  ])
})

test('山前战场万箭齐发先问八卦，判定未出闪时再用新提示中的手牌',async ({page}) => {
  const sent = await connect(page,'barrage')
  await expect(page.locator('.decision button')).toHaveText(['发动','不发动'])
  await expect(page.locator('.hand-card.playable')).toHaveCount(0)
  await page.getByRole('button',{name:'发动',exact:true}).click()
  await expect(page.locator('.decision .hint')).toContainText('万箭齐发')
  await page.locator('.hand-card.playable').click()
  await page.locator('.decision button.primary').click()
  await expect.poll(() => sent.map(i => [i.actionId,i.promptId])).toEqual([
    ['choice:use-armor',11],['choice:new-card',12],
  ])
})

test('八卦先问不会挡住国战中独立的亮将选项', async ({page}) => {
  const sent = await connect(page,'reveal')
  await expect(page.locator('.hand-card.playable')).toHaveCount(0)
  await page.getByRole('button',{name:'亮出主将',exact:true}).click()
  await expect.poll(()=>sent.map(s=>s.actionId)).toEqual(['reveal'])
})

test('身份局也先询问八卦，缺少真实跳过动作时保留服务端普通响应项',() => {
  const view: RoomView = responseView([dodge,hit,skip,activate])
  delete view.game!.wushuang
  view.room.modeId = 'identity:classic-5'
  expect(projectDecision(view).state.actions.map(a => a.id)).toEqual(['choice:use-armor','choice:keep-armor'])
  expect(projectDecision(view).state.availableCards).toEqual([])
  const missingSkip = {...view,actions:view.actions.filter(a => a.id !== 'choice:keep-armor')}
  expect(projectDecision(missingSkip).state.availableCards).toContain(2)
  expect(projectDecision(missingSkip).state.options.map(a => a.id)).toContain('choice:hit')
})
