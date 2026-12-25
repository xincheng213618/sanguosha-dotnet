import { expect, test, type Page } from '@playwright/test'
import { action, card, player, room } from './fixtures'
import type { BattleCue, RoomInput, RoomView } from '../src/game/protocol'

const faces = ['杀','杀','桃','闪','南蛮入侵','酒','决斗','桃园结义'].map((displayName, i) => ({
  ...card(i + 101, ['Slash','Slash','Peach','Dodge','BarbarianAssault','Alcohol','Duel','PeachGarden'][i],
    i % 2 ? 'Spade' : 'Heart'), displayName,
}))
const open: BattleCue = {sequence:1, revision:14, kind:'PublicReveal', sourceSeat:-1, targetSeats:[],
  label:'五谷丰登', actorName:'', nature:'Normal', harvest:{stage:'Open', key:1, cards:faces}}
const pick: BattleCue = {...open, sequence:2, kind:'CardTransfer', targetSeats:[1], label:'获得【杀】',
  harvest:{stage:'Pick', key:1, slot:0}}

function selecting() {
  const view = room(faces.slice(1).map(c => action('choice-' + c.id, 'Choice', [c.id])), 'SelectHarvestCard')
  view.room.id = '994412'
  view.room.capacity = 8
  view.cues = [open, pick]
  const g = view.game!
  g.status = 'AwaitingHumanCardSelection'
  g.players = faces.map((_, seat) => ({...player(seat), generalName:seat === 1 ? '周瑜' : '武将' + seat}))
  g.harvestPickerSeat = 0
  g.publicRevealedCards = faces.slice(1)
  g.pendingDecision!.validCardIds = g.publicRevealedCards.map(c => c.id)
  return view
}

async function connect(page: Page, view: RoomView, motion = false) {
  const sent: RoomInput[] = []
  const id = view.room.id
  await page.emulateMedia({ reducedMotion:motion ? 'no-preference' : 'reduce' })
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat', JSON.stringify({
    roomId, token:'b'.repeat(64), seat:0,
  })), id)
  await page.route('**/api/rooms/' + id, route => route.fulfill({json:view}))
  let publish!: () => void
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => {
    publish = () => ws.send(JSON.stringify(view))
    publish()
  }))
  await page.route('**/api/rooms/' + id + '/input', async route => {
    const request = route.request().postDataJSON() as RoomInput
    sent.push(request)
    const game = view.game!
    view.version++
    game.revision++
    game.pendingDecision = null
    game.harvestPickerSeat = 2
    game.publicRevealedCards = faces.slice(2)
    game.players[0].hand.push(faces[1])
    game.players[0].handCount++
    view.actions = []
    view.cues.push({...pick, sequence:3, targetSeats:[0], harvest:{stage:'Pick',key:1,slot:1}})
    await route.fulfill({json:{view, accepted:true}})
  })
  await page.goto('/')
  await expect(page.getByRole('region', {name:'五谷丰登选牌区'})).toBeVisible()
  await expect.poll(() => !!publish).toBe(true)
  return {sent, publish}
}

test.use({hasTouch:true})

test('五谷保留取牌位置和归属，直接点中同名另一张后仍可观看别人选牌', async ({page}) => {
  const {sent} = await connect(page, selecting())
  const row = page.locator('.harvest-cards')
  await expect(row.locator('button')).toHaveCount(8)
  await expect(row.locator('button:enabled')).toHaveCount(7)
  await expect(row.locator('button').first()).toBeDisabled()
  await expect(row.locator('button').first()).toContainText('周瑜')
  await expect(page.locator('.available-materials,.reference-cards,.action-options,.last-play')).toHaveCount(0)
  await row.locator('[data-harvest-card="102"]').tap()
  await expect(row.locator('[data-harvest-owner="0"]')).toHaveCount(1)
  await expect(row.locator('button:enabled')).toHaveCount(0)
  await expect(row.locator('button')).toHaveCount(8)
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  expect(sent).toHaveLength(1)
  expect(sent[0]).toMatchObject({actionId:'choice-102', promptId:11, expectedRevision:15, cardIds:[], targetSeats:[]})
})

test('领取时从原位飞向手牌，旧牌不重复飞行，演出结束清理飞牌', async ({page}) => {
  const {sent} = await connect(page, selecting(), true)
  await expect(page.locator('.fx-host canvas')).toHaveCount(1)
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  await Promise.all([
    page.waitForSelector('.harvest-flight[data-kind="Slash"]', {state:'attached'}),
    page.locator('[data-harvest-card="102"]').tap(),
  ])
  await expect(page.locator('.harvest-slot.is-taken')).toHaveCount(2)
  await expect(page.locator('[data-fx-hand] [data-card-id="102"]')).toHaveCount(1)
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  expect(sent).toHaveLength(1)
})

test('旧版公开快照在浅横屏仍然可以触控选牌', async ({page}) => {
  await page.setViewportSize({width:812,height:375})
  const view = selecting()
  view.cues = []
  delete view.game!.harvestPickerSeat
  const {sent} = await connect(page, view)
  await expect(page.locator('.harvest-slot:enabled')).toHaveCount(7)
  await page.locator('[data-harvest-card="102"]').tap()
  await expect.poll(() => sent.map(item => item.actionId)).toEqual(['choice-102'])
})

test('旁观选牌到轮到本人保留同一组牌，关闭动画也按领取顺序逐张标记', async ({page}) => {
  const view = selecting(), game = view.game!
  const prompt = game.pendingDecision!
  game.pendingDecision = null
  game.harvestPickerSeat = 2
  game.players[1].isGeneralPublic = false
  game.players[2].generalName = '界左慈（移动版）'
  game.players[2].isHuman = game.players[3].isHuman = false
  game.tableOrder = [1,2,3,4,5,6,7,0]
  view.actions = []
  const {sent, publish} = await connect(page, view)
  const pool = page.locator('.harvest')
  await expect(pool.locator('button')).toHaveCount(8)
  await expect(pool.locator('button:enabled')).toHaveCount(0)
  await expect(pool).not.toContainText('周瑜')
  await expect(pool).toContainText('1号位')
  await expect(pool).toContainText('界左慈选牌中')
  const history = await pool.evaluateHandle(panel => {
    const frames: string[][] = []
    const observer = new MutationObserver(() => frames.push(
      Array.from(panel.querySelectorAll('[data-harvest-owner]'), card => card.getAttribute('data-harvest-card')!)))
    observer.observe(panel, {subtree:true,attributes:true,attributeFilter:['data-harvest-owner']})
    return () => { observer.disconnect(); return frames }
  })
  // One server update includes two AI picks. The first picks from the
  // middle and the next picks from its left. Both keep their original slot.
  for (const [seat,slot] of [[2,4],[3,1]]) {
    view.cues.push({...pick, sequence:seat+1, targetSeats:[seat], label:'获得【' + faces[slot].displayName + '】',
      harvest:{stage:'Pick',key:1,slot}})
    game.players[seat].handCount++
  }
  view.version++
  game.revision++
  game.harvestPickerSeat = 0
  const live = faces.filter((_,i) => ![0,1,4].includes(i))
  game.publicRevealedCards = live
  game.pendingDecision = {...prompt,revision:game.revision,validCardIds:live.map(c => c.id)}
  view.actions = live.map(c => action('choice-' + c.id, 'Choice', [c.id]))
  publish()
  await expect(pool.locator('button:enabled')).toHaveCount(5)
  expect(await history.evaluate(read => read())).toEqual([['101','105'],['101','102','105']])
  await expect(pool.locator('[data-harvest-card="105"]')).toContainText('界左慈')
  await expect(pool.locator('[data-harvest-card="102"]')).toContainText('武将3')
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  expect(sent).toHaveLength(0)
})

test('横屏无懈响应不遮挡公开牌，响应结束后仍在原位取牌', async ({page}) => {
  await page.setViewportSize({width:812,height:375})
  const view = selecting(), game = view.game!
  game.players[0].hand[0] = {...card(1,'Nullification'), displayName:'无懈可击'}
  game.harvestPickerSeat = 2
  game.pendingDecision = {...game.pendingDecision!,kind:'Nullification',validCardIds:[1],
    prompt:'请对这张五谷丰登使用无懈可击',incomingCard:'Harvest',requiredCardKind:'Nullification'}
  view.actions = [action('use','Choice',[1],[],{playedCardKind:'Nullification'}),
    action('pass','Choice',[],[],{isDecline:true,label:'不使用'})]
  view.decisionClock = {seat:0,windowId:11,durationMilliseconds:20000,remainingMilliseconds:20000,delayMilliseconds:0}
  const {sent, publish} = await connect(page, view)
  await expect(page.locator('.harvest-slot')).toHaveCount(8)
  await expect(page.locator('.harvest-slot:enabled')).toHaveCount(0)
  await expect(page.locator('.harvest-caption')).toContainText('等待无懈可击')
  await expect(page.getByRole('timer')).toBeVisible()
  await expect.poll(() => page.locator('.harvest-panel').evaluate(panel =>
    document.querySelector('.instructions')!.getBoundingClientRect().top - panel.getBoundingClientRect().bottom
  )).toBeGreaterThan(0)
  const slots = () => page.locator('.harvest-slot').evaluateAll(cards => cards.map(card => {
    const box = card.getBoundingClientRect()
    return [box.left,box.top,box.width,box.height]
  }))
  const locked = await slots()
  // An interrupt can itself open a nested prompt, e.g. a challenge to a virtual counterspell.
  game.pendingDecision = {...game.pendingDecision!,kind:'ProgramTrigger',revision:++game.revision,
    promptId:{value:11},prompt:'是否质疑此牌？',requiredCardKind:null,validCardIds:[]}
  view.version++
  view.actions = [action('question','Choice',[],[],{label:'质疑'}),
    action('pass','Choice',[],[],{isDecline:true,label:'不质疑'})]
  publish()
  await expect(page.locator('.harvest-caption')).toContainText('等待响应')
  await expect(page.locator('.harvest-slot:enabled')).toHaveCount(0)
  expect(await slots()).toEqual(locked)
  const next = selecting()
  game.pendingDecision = {...next.game!.pendingDecision!,revision:++game.revision,promptId:{value:12}}
  game.harvestPickerSeat = 0
  view.version++
  view.actions = next.actions
  delete view.decisionClock
  publish()
  await expect(page.locator('.harvest-slot:enabled')).toHaveCount(7)
  expect(await slots()).toEqual(locked)
  expect(sent).toHaveLength(0)
})
