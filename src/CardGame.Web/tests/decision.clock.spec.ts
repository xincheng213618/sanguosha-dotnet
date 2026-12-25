import { expect, test, type Page } from '@playwright/test'
import type { RoomView } from '../src/game/protocol'
import { action, card, player, room } from './fixtures'

function timedRoom() {
  const first = room([action('end', 'EndPlay')])
  first.room.id = '626848'
  first.decisionClock = { windowId: 101, seat: 0, durationMilliseconds: 20000, remainingMilliseconds: 20000, delayMilliseconds: 0 }
  return first
}

async function watch(page: Page, view: RoomView) {
  const token = '5'.repeat(64)
  let update!: (view: RoomView) => void
  const requests: string[] = []
  page.on('request', r => { if (r.method() === 'POST') requests.push(r.url()) })
  await page.addInitScript(seat => {
    sessionStorage.setItem('card.seat', JSON.stringify(seat))
    localStorage.setItem('card.profile', JSON.stringify({effects:false}))
  }, { roomId: view.room.id, seat: 0, token })
  await page.route('**/api/rooms/' + view.room.id, r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream', socket => socket.onMessage(() => {
    update = next => socket.send(JSON.stringify(next))
    update(view)
  }))
  await page.goto('/')
  await expect.poll(() => !!update).toBe(true)
  await expect(page.locator('.instructions')).toBeVisible()
  return { requests, send() {
    view.version++
    update(view)
  } }
}

test('八人联机的装备、思考提示、读秒与出杀次数都避开下一位武将', async ({page}) => {
  const view = timedRoom()
  const game = view.game!
  game.players = Array.from({length:8},(_,seat)=>player(seat))
  game.currentSeat = view.decisionClock!.seat = 2
  game.pendingDecision = null
  view.actions = []
  Object.assign(game.players[2],{handCount:15,handLimit:3,slashCount:4,slashLimit:1,equipment:[
    {...card(6,'SilverLion'),displayName:'白银狮子',occupiedEquipmentSlot:'Armor'},
    {...card(7,'Hualiu'),displayName:'骅骝',occupiedEquipmentSlot:'DefensiveHorse'},
    {...card(8,'OffensiveHorse'),displayName:'赤兔',occupiedEquipmentSlot:'OffensiveHorse'},
  ]})
  await watch(page,view)
  const actor = page.locator('.station .fighter.turn')
  await expect(actor.locator('.equipped-row')).toHaveCount(3)
  await expect(actor.locator('.decision-clock')).toBeVisible()
  const next = page.locator('[data-fx-seat="1"] .face')
  for (const [width,height] of [[2010,1206],[1366,768],[812,375],[489,835],[320,568]]) {
    await page.setViewportSize({width,height})
    const gear = (await actor.locator('.equipped').boundingBox())!
    const waiting = (await actor.locator('.waiting-turn').boundingBox())!
    const quota = (await actor.locator('.slash-quota').boundingBox())!
    expect(waiting.y + waiting.height).toBeLessThanOrEqual(gear.y)
    expect(quota.y + quota.height).toBeLessThanOrEqual((await next.boundingBox())!.y)
    expect(quota.x + quota.width).toBeLessThanOrEqual(width)
  }
})

test('联机按同一操作窗口倒数，刷新不续时，超时只由房间处理', async ({page}) => {
  await page.clock.install()
  const view = timedRoom()
  const {requests, send} = await watch(page,view)
  const mine = page.getByRole('timer',{name:'你的操作剩余时间'})
  await expect(mine).toBeVisible()
  await page.clock.fastForward(8000)
  await expect(mine).toHaveText(/^(?:11|12) 秒$/)
  send()
  await page.clock.fastForward(9000)
  await expect(mine).toHaveText(/^[23] 秒$/)
  await expect(mine).toHaveAttribute('data-urgent','true')
  await page.clock.fastForward(3500)
  await expect(mine).toHaveText('0 秒')
  expect(requests).toEqual([])

  view.decisionClock!.windowId++
  view.decisionClock!.seat = 1
  view.actions = []
  view.game!.pendingDecision = null
  view.game!.currentSeat = 1
  view.game!.players[1].generalName = '公明'
  Object.assign(view.game!.players[1], {handCount:15,handLimit:3,slashCount:4,slashLimit:1})
  send()
  const other = page.getByRole('timer',{name:'其他玩家操作剩余时间'})
  await expect(other).toHaveText('20 秒')
  const active = page.locator('.station .fighter.turn')
  await expect(active.getByRole('timer')).toHaveCount(1)
  await expect(active.locator('.hand-total')).toHaveText('15/3')
  await expect(active.locator('.slash-quota')).toHaveText('出杀次数 4 / 1')
  await expect(page.locator('.waiting-action')).toHaveText('等待公明出牌')
  await expect(mine).toHaveCount(0)
  view.decisionClock!.windowId++
  view.decisionClock!.seat = null
  view.game!.players[1].slashLimit = 2147483647
  view.decisionClock!.remainingMilliseconds = 4500
  send()
  await expect(page.locator('.waiting-action')).toHaveText('等待其他玩家行动')
  await expect(other).toHaveText('5 秒')
  await expect(active.locator('.slash-quota')).toHaveText('出杀次数 4 / ∞')
  view.decisionClock = null
  delete view.game!.players[1].slashLimit
  send()
  await expect(other).toHaveCount(0)
  await expect(active.locator('.slash-quota')).toHaveCount(0)
})

test('单人对 AI 保持无限操作时间，即使收到了上一刻的多人读秒', async ({page}) => {
  const view = timedRoom()
  view.room.humans = 1
  view.room.ai = 4
  const {send} = await watch(page,view)
  await expect(page.locator('.decision')).toBeVisible()
  await expect(page.locator('.decision-clock')).toHaveCount(0)
  view.decisionClock = null
  send()
  await expect(page.locator('.decision-clock')).toHaveCount(0)
})
