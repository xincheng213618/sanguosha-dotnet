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
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/' + id + '/input', async route => {
    const request = route.request().postDataJSON() as RoomInput
    sent.push(request)
    const game = view.game!
    view.version++
    game.revision++
    game.pendingDecision = null
    game.harvestPickerSeat = 2
    game.publicRevealedCards = faces.slice(2)
    view.actions = []
    view.cues.push({...pick, sequence:3, targetSeats:[0], harvest:{stage:'Pick',key:1,slot:1}})
    await route.fulfill({json:{view, accepted:true}})
  })
  await page.goto('/')
  await expect(page.getByRole('region', {name:'五谷丰登选牌区'})).toBeVisible()
  return sent
}

test.use({hasTouch:true})

test('五谷保留取牌位置和归属，直接点中同名另一张后仍可观看别人选牌', async ({page}) => {
  const sent = await connect(page, selecting())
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
  const sent = await connect(page, selecting(), true)
  await expect(page.locator('.fx-host canvas')).toHaveCount(1)
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  await Promise.all([
    page.waitForSelector('.harvest-flight[data-kind="Slash"]', {state:'attached'}),
    page.locator('[data-harvest-card="102"]').tap(),
  ])
  await expect(page.locator('.harvest-slot.is-taken')).toHaveCount(2)
  await expect(page.locator('.harvest-flight')).toHaveCount(0)
  expect(sent).toHaveLength(1)
})

test('旧版公开快照在浅横屏仍然可以触控选牌', async ({page}) => {
  await page.setViewportSize({width:812,height:375})
  const view = selecting()
  view.cues = []
  delete view.game!.harvestPickerSeat
  const sent = await connect(page, view)
  await expect(page.locator('.harvest-slot:enabled')).toHaveCount(7)
  await page.locator('[data-harvest-card="102"]').tap()
  await expect.poll(() => sent.map(item => item.actionId)).toEqual(['choice-102'])
})
