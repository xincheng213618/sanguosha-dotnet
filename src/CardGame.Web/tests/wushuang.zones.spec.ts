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

test('过河拆桥同排显示暗背、装备、判定；不按公开手牌推断暗牌位',async ({page}) => {
  const sent = await pick(page,table())
  const picker = page.locator('.ws-zone-options')
  await expect(page.locator('.decision .hint')).toHaveText('【过河拆桥】请选择要弃置的一张牌')
  await expect(picker.locator('.ws-zone-caption')).toHaveText(['手牌 1','手牌 2','手牌 3','装备','判定'])
  await expect(picker.locator('.concealed-card')).toHaveCount(3)
  await expect(picker.locator('[data-kind=Peach],[data-kind=Alcohol]')).toHaveCount(0)
  await expect(picker.getByRole('button',{name:'的卢 对张飞使用【过河拆桥】，选择其装备【的卢】'}))
    .toHaveAttribute('title','2号装备 · ♣9 的卢')
  for (const [width,height] of [[1990,1247],[1366,768],[812,375],[320,568],[480,320]]) {
    await page.setViewportSize({width,height})
    const layout = await picker.evaluate(el => {
      const fighter = document.querySelector('.station .fighter')!.getBoundingClientRect()
      const hint = document.querySelector('.decision .hint')!.getBoundingClientRect()
      const clear = [...el.querySelectorAll('button'),document.querySelector('.duel-store')!].every(button => {
        const r = button.getBoundingClientRect()
        return button.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))
      })
      return clear && hint.top >= fighter.bottom && el.scrollWidth <= el.clientWidth && el.scrollHeight <= el.clientHeight
    })
    expect(layout,width + '×' + height).toBe(true)
  }
  expect(sent).toHaveLength(0)
  await picker.getByRole('button',{name:'对张飞使用【过河拆桥】 · 暗手牌位 2'}).click()
  await expect.poll(() => sent).toMatchObject([{actionId:'hidden',targetHandSlot:1,cardIds:[],targetSeats:[]}])
})

test('顺手牵羊不展示缺少合法动作的判定牌，点击装备无需再次选区域',async ({page}) => {
  const view = table('Snatch')
  view.actions = view.actions.filter(a => a.id !== 'delay')
  const sent = await pick(page,view)
  const picker = page.locator('.ws-zone-options')
  await expect(page.locator('.decision .hint')).toHaveText('【顺手牵羊】请选择要获得的一张牌')
  await expect(picker.locator('[data-kind=Indulgence]')).toHaveCount(0)
  await picker.locator('[data-kind=Dilu]').click()
  await expect.poll(() => sent).toMatchObject([{actionId:'horse',cardIds:[],targetSeats:[]}])
  expect(sent[0].targetHandSlot).toBeUndefined()
})

test('显式选牌仅展示当前席位可见的目标牌，未知手牌不向客户端补全',async ({page}) => {
  const view = table()
  view.actions = [49,50].map(id => action('card-' + id,'Dismantlement',[1],[1],{targetCardId:id}))
  const sent = await pick(page,view)
  const picker = page.locator('.ws-zone-options')
  await expect(picker.locator('.ws-zone-caption')).toHaveText(['明牌','暗牌'])
  await expect(picker.locator('[data-kind=Alcohol]')).toHaveCount(0)
  await expect(picker).not.toContainText('私有牌名')
  await picker.locator('[data-kind=Peach]').click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['card-49'])
})

test('显式指向自己的手牌时显示本席牌面，选择不走暗牌位',async ({page}) => {
  const view = table()
  view.actions = [2,5].map(id => action('own-' + id,'Dismantlement',[1],[0],{targetCardId:id}))
  const sent = await pick(page,view)
  const picker = page.locator('.ws-zone-options')
  await expect(picker.locator('.ws-zone-caption')).toHaveText(['手牌','装备'])
  await picker.locator('[data-kind=Dodge]').click()
  await expect.poll(() => sent.map(i => i.actionId)).toEqual(['own-2'])
  expect(sent[0].targetHandSlot).toBeUndefined()
})

test('仅一件可用装备走普通确认；多来源操作和非单骑模式保留完整选项',() => {
  const view = table()
  function selected() {
    const next = projectDecision(view).selectCard(1)
    return projectDecision(view,next)
  }
  const choices = view.actions
  view.actions = [choices[1]]
  expect(selected().state.options).toEqual([])
  expect(selected().input()?.actionId).toEqual('horse')
  view.actions = [...choices,action('special','Dismantlement',[1],[1],{targetCardId:7})]
  expect(selected().state.zonePicker).toBeUndefined()
  view.actions = choices
  delete view.game!.wushuang
  expect(selected().state.zonePicker).toBeUndefined()
})
