import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
import { projectDecision } from '../src/game/decision'
import type { RoomInput, RoomView } from '../src/game/protocol'

function table(kind:'Dismantlement'|'Snatch' = 'Dismantlement') {
  const name = kind === 'Snatch' ? '顺手牵羊' : '过河拆桥'
  const label = '对张飞使用【' + name + '】'
  const view = room([
    action('hidden',kind,[1],[1],{label}),
    action('horse',kind,[1],[1],{label:label + '，选择其装备【的卢】',targetCardId:7}),
    action('delay',kind,[1],[1],{label:label + '，选择其判定区【乐不思蜀】',targetCardId:8}),
    action('end','EndPlay'),
  ])
  Object.assign(view.room,{id:'934621',modeId:'wushuang:solo',modeName:'单骑无双',capacity:2,ai:0})
  const game = view.game!
  game.wushuang = {
    seat:0,level:1,experience:0,experienceToNextLevel:0,tokens:1,extraSkillIds:[],tacticIds:[2288],
    offers:[],purchasedOffers:[],canShop:false,canPreview:true,rerollCost:1,levelUpCost:0,
    remainingMilliseconds:754000,revision:2,firstNormalSeat:0,extraSkillCapacity:2,freeRerolls:0,
    replaceableOriginalSkillIds:[],phase:'Closed',windowId:1,isLocked:false,
  }
  const [me,target] = game.players
  me.hand[0] = {...card(1,kind),displayName:name}
  me.hand[1].displayName = '闪'
  me.wushuangTacticIds = [2288]
  target.handCount = 3
  target.hand = [{...card(49,'Peach'),displayName:'桃',publicHandOwnerSeat:1},
    {...card(50,'Alcohol'),displayName:'私有牌名'}]
  target.equipment = [{...card(7,'Dilu','Club'),displayName:'的卢'}]
  target.judgment = [{...card(8,'Indulgence','Heart'),displayName:'乐不思蜀'}]
  return view
}

async function pick(page: Page, view: RoomView) {
  const sent: RoomInput[] = []
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(id => sessionStorage.setItem('card.seat',JSON.stringify({
    roomId:id,seat:0,token:'f'.repeat(64),
  })),view.room.id)
  const url = '**/api/rooms/' + view.room.id
  await page.route(url,r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream',ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route(url + '/input',async r => {
    sent.push(r.request().postDataJSON())
    view.version++
    view.game!.pendingDecision!.revision = ++view.game!.revision
    view.game!.pendingDecision!.promptId.value++
    view.actions = [action('end','EndPlay')]
    await r.fulfill({json:{accepted:true,view}})
  })
  await page.goto('/')
  await page.locator('.hand-card[data-card-id="1"]').click()
  return sent
}

test('过河拆桥分行显示暗背、装备、判定；不按公开手牌推断暗牌位',async ({page}) => {
  const sent = await pick(page,table())
  const picker = page.locator('.target-card-picker')
  await expect(picker.getByRole('status')).toHaveText('过河拆桥弃置甲的一张牌')
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区','装备区','判定区'])
  await expect(picker.locator('.concealed-card')).toHaveCount(3)
  await expect(picker.locator('[data-kind=Peach],[data-kind=Alcohol]')).toHaveCount(0)
  await expect(picker.getByRole('button',{name:'的卢 ♣9'}))
    .toHaveAttribute('title','2号装备 · ♣9 的卢')
  await expect(picker.locator('.actions,.available-materials,.hint')).toHaveCount(0)
  for (const [width,height] of [[1990,1247],[1366,768],[812,375],[390,844],[320,568],[480,320]]) {
    await page.setViewportSize({width,height})
    const layout = await picker.evaluate(el => {
      const panel = el.getBoundingClientRect()
      const arena = document.querySelector('.arena')!.getBoundingClientRect()
      const zones = [...el.querySelectorAll('.target-zone')].map(z => z.getBoundingClientRect())
      const clear = [...el.querySelectorAll('button'),document.querySelector('.duel-store')!].every(button => {
        const r = button.getBoundingClientRect()
        return button.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))
      })
      const list = el.querySelector('.action-options')!
      return clear && panel.top >= arena.top && panel.bottom <= arena.bottom &&
        list.scrollHeight <= list.clientHeight && list.scrollWidth <= list.clientWidth &&
        zones.every((z,i) => !i || zones[i-1].bottom <= z.top) &&
        el.scrollWidth <= el.clientWidth && el.scrollHeight <= el.clientHeight
    })
    expect(layout,width + '×' + height).toBe(true)
    if (width === 390) expect((await picker.locator('[data-kind=Dilu]').boundingBox())!.width).toBeGreaterThan(62)
  }
  expect(sent).toHaveLength(0)
  await picker.getByRole('button',{name:'过河拆桥 · 暗手牌位 2'}).click()
  await expect.poll(() => sent).toMatchObject([{actionId:'hidden',targetHandSlot:1,cardIds:[],targetSeats:[]}])
})

test('顺手牵羊不展示缺少合法动作的判定牌，点击装备无需再次选区域',async ({page}) => {
  const view = table('Snatch')
  view.actions = view.actions.filter(a => a.id !== 'delay')
  view.game!.players[1].handCount = 6
  view.decisionClock = {windowId:1,seat:0,durationMilliseconds:20000,remainingMilliseconds:14000,delayMilliseconds:0}
  const sent = await pick(page,view)
  const picker = page.locator('.target-card-picker')
  await expect(picker.getByRole('status')).toHaveText('顺手牵羊获得甲的一张牌')
  await expect(picker.getByRole('group')).toHaveCount(2)
  await expect(picker.getByRole('timer')).toHaveCount(1)
  await expect(picker.locator('.sealed-card')).toHaveCount(6)
  await expect(picker.locator('[data-kind=Indulgence]')).toHaveCount(0)
  for (const [width,height] of [[1680,1050],[1366,768],[812,375],[320,568],[480,320]]) {
    await page.setViewportSize({width,height})
    const layout = await picker.evaluate(el => {
      const panel = el.getBoundingClientRect()
      const list = el.querySelector('.action-options')!
      const timer = el.querySelector('[role=timer]')!.getBoundingClientRect()
      const clear = [...el.querySelectorAll('button')].every(button => {
        const r = button.getBoundingClientRect()
        return button.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))
      })
      return clear && timer.bottom <= panel.bottom && list.scrollHeight <= list.clientHeight &&
        list.scrollWidth <= list.clientWidth
    })
    expect(layout,width + '×' + height).toBe(true)
  }
  await picker.locator('[data-kind=Dilu]').click()
  await expect.poll(() => sent).toMatchObject([{actionId:'horse',cardIds:[],targetSeats:[]}])
  expect(sent[0].targetHandSlot).toBeUndefined()
})

test('山河图长手牌横向查看，不挤掉装备和判定区，末位牌背仍提交原牌位',async ({page}) => {
  const view = table()
  delete view.game!.wushuang
  view.room.modeId = 'campaign:shanhe-battle'
  view.game!.players[1].handCount = 30
  view.game!.players[0].shanheTactics = [{id:'one',name:'战法',description:'战法'}]
  view.actions[0].label = '不应泄露的旧手牌信息'
  await page.setViewportSize({width:390,height:760})
  const sent = await pick(page,view)
  const picker = page.locator('.target-card-picker')
  await expect(picker.getByRole('button',{name:/不应泄露/})).toHaveCount(0)
  await expect(picker.locator('.sealed-card')).toHaveCount(30)
  await expect(picker.locator('[data-kind=Dilu]')).toBeInViewport({ratio:1})
  await expect(picker.locator('[data-kind=Indulgence]')).toBeInViewport({ratio:1})
  const last = picker.locator('[data-hand-slot="29"]')
  await last.scrollIntoViewIfNeeded()
  await last.click()
  await expect.poll(()=>sent).toMatchObject([{actionId:'hidden',targetHandSlot:29}])
})

test('显式选牌仅展示当前席位可见的目标牌，未知手牌不向客户端补全',async ({page}) => {
  const view = table()
  view.actions = [49,50].map(id => action('card-' + id,'Dismantlement',[1],[1],{targetCardId:id}))
  const sent = await pick(page,view)
  const picker = page.locator('.target-card-picker')
  await expect(picker.getByRole('group',{name:'手牌区'}).locator('.sealed-card')).toHaveCount(1)
  await expect(picker.locator('[data-kind=Alcohol]')).toHaveCount(0)
  await expect(picker).not.toContainText('私有牌名')
  await picker.locator('[data-kind=Peach]').click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['card-49'])
})

test('显式指向自己的手牌时显示本席牌面，选择不走暗牌位',async ({page}) => {
  const view = table()
  view.actions = [2,5].map(id => action('own-' + id,'Dismantlement',[1],[0],{targetCardId:id}))
  const sent = await pick(page,view)
  const picker = page.locator('.target-card-picker')
  await expect(picker.locator('.target-zone > b')).toHaveText(['手牌区','装备区'])
  await picker.locator('[data-kind=Dodge]').click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['own-2'])
  expect(sent[0].targetHandSlot).toBeUndefined()
})

test('仅一张可用判定牌也能直接点牌，不显示其他行',async ({page}) => {
  const view = table('Snatch')
  view.actions = view.actions.filter(a => a.id === 'delay' || a.id === 'end')
  const sent = await pick(page,view)
  const picker = page.locator('.target-card-picker')
  await expect(picker.locator('.target-zone > b')).toHaveText(['判定区'])
  await expect(picker.locator('.actions')).toHaveCount(0)
  await picker.locator('[data-kind=Indulgence]').click()
  await expect.poll(() => sent.map(s => s.actionId)).toEqual(['delay'])
})

test('仅一件可用装备仍可按回车确认，多来源操作保留完整选项，所有模式共用牌区',() => {
  const view = table()
  function selected() {
    const next = projectDecision(view).selectCard(1)
    return projectDecision(view,next)
  }
  const choices = view.actions
  view.actions = [choices[1]]
  expect(selected().state.options).toEqual([])
  expect(selected().state.zonePicker?.zones.map(z => z.name)).toEqual(['装备区'])
  expect(selected().input()?.actionId).toEqual('horse')
  view.actions = [...choices,action('special','Dismantlement',[1],[1],{targetCardId:7})]
  expect(selected().state.zonePicker).toBeUndefined()
  view.actions = choices
  delete view.game!.wushuang
  expect(selected().state.zonePicker?.zones.map(z => z.name)).toEqual(['手牌区','装备区','判定区'])
  view.actions = [{...choices[0],deferTargetHand:true}]
  expect(selected().state.zonePicker).toBeUndefined()
  expect(selected().input()?.actionId).toBe('hidden')
  expect(selected().input(0)).toBeNull()
})
