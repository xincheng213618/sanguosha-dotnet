import { expect, test, type Locator, type Page } from '@playwright/test'
import type { JoinRoomResult, RoomConnection, RoomReply } from '../src/game/protocol'

// The fixture obtains a fresh quick game, then restores its tab like a reload.
// Every general, card, target and purchase goes through the actual controls.
const seats = new WeakMap<Page, RoomConnection>()
test.afterEach(async ({page}) => {
  const seat = seats.get(page)
  if (seat) await page.request.delete('/api/rooms/' + seat.roomId + '/member',
    {headers: {Authorization: 'Bearer ' + seat.token}})
})

async function enter(page: Page, modeId: string, confirmOpeningHand = false, humanRole?:'Lord') {
  await page.emulateMedia({reducedMotion:'reduce'})
  const r = await page.request.post('/api/rooms/quick', {
    data: {name:'实战检查', playerName:'实战检查', modeId, manualDiscard:true, confirmOpeningHand,humanRole},
  })
  expect(r.ok()).toBeTruthy()
  const {connection} = await r.json() as JoinRoomResult
  seats.set(page, connection)
  await page.addInitScript(seat => sessionStorage.setItem('card.seat', JSON.stringify(seat)), connection)
  await page.goto('/')
  await expect(page.locator('.draft')).toBeVisible()
}

test('回座不等图鉴，断线后补齐立绘且不丢当前选将',async ({page})=>{
  let resume!:()=>void
  const delayed=new Promise<void>(resolve=>{resume=resolve})
  let portraitRequests=0
  await page.route('**/api/card-index',async route=>{await delayed; await route.continue()})
  await page.route('**/api/artwork',async route=>{
    if (++portraitRequests===1) return route.abort()
    await delayed
    await route.continue()
  })
  try {
    await enter(page,'identity:lan-5')
    await expect(page.locator('.link-badge')).toHaveText('在线')
    const first=page.locator('.candidate').first()
    await first.click()
    await expect(page.locator('.deploy')).toHaveText('确认出征')
    const cards=page.waitForResponse(r=>r.url().endsWith('/api/card-index'))
    resume()
    await cards
    await expect(first.locator('img')).not.toHaveAttribute('src',/lobby-/)
    await expect(first.locator('.picked')).toBeVisible()
    expect(portraitRequests).toBe(2)
  } finally { resume() }
})

async function press(page: Page, control: Locator) {
  const [response] = await Promise.all([
    page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/input')),
    control.click(),
  ])
  expect(response.ok()).toBeTruthy()
  const result = await response.json() as RoomReply
  expect(result.accepted, result.error ?? 'No answer received').toBeTruthy()
  return result.view
}

async function choose(page: Page) {
  await page.locator('.candidate:enabled').first().click()
  return press(page,page.locator('.deploy:enabled'))
}

test('单人改选身份保留起手设置，旧凭证失效且公开主公可见', async ({page}) => {
  await enter(page,'identity:classic-5',true,'Lord')
  const old = seats.get(page)!
  await expect(page.locator('.draft-lord')).toHaveCount(0)
  await page.locator('.candidate').first().click()
  await page.getByRole('button',{name:'改选身份'}).click()
  const [response] = await Promise.all([
    page.waitForResponse(r=>r.url().endsWith('/api/rooms/quick')),
    page.getByRole('button',{name:'反贼',exact:true}).click(),
  ])
  const next = await response.json() as JoinRoomResult
  seats.set(page,next.connection)
  expect(next.connection.roomId).not.toBe(old.roomId)
  expect(next.view.quickIdentity?.confirmOpeningHand).toBeTruthy()
  expect(next.view.game!.players[next.view.viewerSeat].role).toBe('Rebel')
  const lord = next.view.game!.players.find(p=>p.role==='Lord')!
  await expect(page.locator('.draft-lord')).toContainText(lord.generalName)
  await expect(page.locator('.candidate[aria-pressed=true]')).toHaveCount(0)
  await expect.poll(async ()=>(await page.request.get('/api/rooms/' + old.roomId, {
    headers:{Authorization:'Bearer ' + old.token},
  })).status()).not.toBe(200)
  const after = await choose(page)
  expect(after.quickIdentity).toBeFalsy()
  await expect(page.getByRole('button',{name:'改选身份'})).toHaveCount(0)
})

test('Qixing exchanges equal private sets, stops before the next offer and preserves new decisions', async ({page}) => {
  await enter(page,'identity:classic-8',false,'Lord')
  await press(page,page.locator('.draft-buttons .secondary').first())
  await page.getByRole('textbox',{name:'搜索武将或技能'}).fill('狂风群雾')
  const faction = await choose(page)
  expect(faction.game?.pendingDecision?.kind).toBe('SelectFaction')
  const start = await press(page,page.locator('.action-options button').first())
  const before = start.game!.players.find(p => p.seat === start.viewerSeat)!
  expect(start.game!.pendingDecision?.skillPrompt?.skillId).toBe('mobile-god:qixing')
  expect(before.privateReserveCards).toHaveLength(7)
  const panel = page.getByRole('region',{name:'七星交换'})
  const stars = panel.getByRole('group',{name:'星'}).locator('button')
  const hand = panel.getByRole('group',{name:'手牌'}).locator('button')
  const swap = page.getByRole('button',{name:'确认交换'})
  await expect(stars).toHaveCount(7)
  await hand.first().click()
  await expect(swap).toBeDisabled()
  await expect(stars).toHaveCount(8)
  await stars.nth(1).click()
  const choices:string[] = []
  page.on('request',r => { if (r.url().endsWith('/input')) choices.push(r.postDataJSON().actionId) })
  const incoming = before.privateReserveCards![0].id
  const outgoing = before.hand[0].id
  const completed = page.waitForResponse(r => r.url().endsWith('/input') &&
    r.request().postDataJSON().actionId === 'choice:private-reserve.' + incoming)
  await swap.click()
  const result = await (await completed).json() as RoomReply
  expect(result.accepted).toBe(true)
  const after = result.view.game!.players.find(p => p.seat === start.viewerSeat)!
  expect(after.hand.map(c => c.id)).toContain(incoming)
  expect(after.privateReserveCards?.map(c => c.id)).toContain(outgoing)
  expect(result.view.game?.pendingDecision?.choices[0]?.parameters['binding-id']).toBe('draw-exchange')
  await expect(panel).toBeVisible()
  await expect(swap).toBeDisabled()
  expect(choices.slice(1)).toEqual(['choice:private-reserve.' + outgoing,'choice:private-reserve.finish',
    'choice:private-reserve.' + incoming])
  await press(page,page.getByRole('button',{name:'不交换'}))
  await expect(panel).toHaveCount(0)
})

test('national battle keeps both generals secret through manual opening-hand replacement, then reveals one', async ({page}) => {
  await enter(page,'national:lite-4',true)
  await expect(page.getByRole('heading',{name:'选定主将'})).toBeVisible()
  await choose(page)
  await expect(page.getByRole('heading',{name:'选定副将'})).toBeVisible()
  await choose(page)
  await expect(page.locator('.self .face > img')).toHaveCount(2)
  await expect(page.locator('.station .face > img')).toHaveCount(0)
  await expect(page.locator('.station .unknown')).toHaveCount(3)
  const outgoing = page.locator('.hand-card.playable').first()
  const oldId = Number(await outgoing.getAttribute('data-card-id'))
  await outgoing.click({position:{x:12,y:28}})
  const offered = page.locator('.action-options button').filter({has:page.locator('.card-face')}).first()
  const label = await offered.getAttribute('aria-label')
  expect(label).toMatch(/^换为 /)
  await page.keyboard.press('Control+f')
  const search = page.getByRole('searchbox',{name:'搜索换入牌名'})
  await expect(search).toBeFocused()
  await search.fill('不存在的牌')
  await expect(page.getByText('未找到可换的牌，清空搜索')).toBeVisible()
  const name = label!.slice(3)
  await search.fill(name)
  const replacement = page.getByRole('button',{name:label!,exact:true})
  const swapped = await press(page,replacement)
  expect(swapped.game?.pendingDecision?.kind).toBe('OpeningHand')
  const newHand = swapped.game!.players.find(p => p.seat === swapped.viewerSeat)!.hand
  expect(newHand.some(c => c.id === oldId)).toBeFalsy()
  expect(newHand.some(c => c.displayName === name)).toBeTruthy()
  const opening = await press(page,page.getByRole('button',{name:'确定起手牌', exact:true}))
  await expect(page.locator('.reveal-general')).toHaveCount(2)
  const [advice] = await Promise.all([
    page.waitForResponse(r => r.request().method() === 'GET' && r.url().endsWith('/advice')),
    page.getByRole('button',{name:'出牌建议',exact:true}).click(),
  ])
  expect(advice.ok()).toBeTruthy()
  expect((await advice.json()).revision).toBe(opening.game!.revision)
  await expect(page.locator('.advisor h3')).not.toBeEmpty()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  const revealed = await press(page,page.locator('.reveal-general').first())
  const own = revealed.game!.players.find(p => p.seat === revealed.viewerSeat)!
  expect([own.isGeneralPublic,own.isSecondaryGeneralPublic].filter(Boolean)).toHaveLength(1)
  await expect(page.locator('.reveal-general')).toHaveCount(1)
  await page.locator('.self .info-button').click()
  await expect(page.getByRole('dialog').locator('.info-head img')).toHaveCount(2)
})

test('large dual-general roster supports filtering and actual selection on a narrow screen', async ({page}) => {
  await page.setViewportSize({width:390,height:844})
  await enter(page,'identity:classic-dual-8')
  const search = page.getByRole('textbox',{name:'搜索武将或技能'})
  if (!await search.count()) await press(page,page.locator('.draft-buttons .secondary').first())
  await page.keyboard.press('Control+f')
  await expect(search).toBeFocused()
  const first = page.locator('.candidate').first()
  const name = await first.getAttribute('aria-label')
  await search.fill(name!)
  await expect(first).toHaveAttribute('aria-label',name!)
  await search.clear()
  await search.press('ArrowDown')
  await expect(first).toBeFocused()
  const second = await choose(page)
  expect(second.game?.pendingDecision?.kind).toBe('SelectGeneral')
  await choose(page)
  await expect(page.locator('.station')).toHaveCount(7)
  await expect(page.locator('.self .face > img')).toHaveCount(2)
})

test('single-rider opening tactics submit a private market action before its deadline', async ({page}) => {
  await enter(page,'wushuang:solo')
  await choose(page)
  await expect(page.locator('.battle-market .combat-clock')).toBeVisible()
  const result = await press(page,page.locator('.market-offer button:enabled').first())
  expect(result.game?.wushuang?.tacticIds.length).toBeGreaterThan(0)
  await expect(page.locator('.battle-market')).toHaveCount(0)
  await expect(page.locator('.battle-status')).toBeVisible()
})

test('dragon boat displays the four crews and inspection panel', async ({page}) => {
  await enter(page,'activity:dragon-boat-2018')
  const view = await choose(page)
  expect(view.game?.dragonBoatStandings).toHaveLength(4)
  await expect(page.locator('.battle-status > span')).toHaveCount(4)
  await page.locator('.battle-status').click()
  await expect(page.locator('.battle-guide .battle-row')).toHaveCount(view.game!.players.length)
})

test('Guandu 2026 uses the public table order for portraits, inspection and commander numbers', async ({page}) => {
  await enter(page,'activity:guandu-2026',true)
  const view = await choose(page)
  const game = view.game!
  const order = game.tableOrder!
  const guandu = game.guanduActivity!
  expect(order).toHaveLength(8)
  expect(order[0]).toBe(guandu.playerTeamId === 'team:cao' ? guandu.playerCommanderSeat : guandu.opponentCommanderSeat)
  for (const [i,seat] of order.entries()) {
    const portrait = page.locator('.fighter[data-fx-seat="' + seat + '"]')
    await expect(portrait).toHaveAttribute('aria-label', new RegExp('^' + (i + 1) + ' 号位 '))
  }
  await page.locator('.fighter[data-fx-seat="' + order[0] + '"] .info-button').click()
  await expect(page.getByRole('dialog')).toHaveAccessibleName(/^1 号位 /)
  await page.keyboard.press('Escape')
  await page.getByRole('button',{name:'查看战场情报'}).click()
  await expect(page.locator('.battle-guide')).toContainText('己方主帅 ' + (order.indexOf(guandu.playerCommanderSeat) + 1) +
    ' 号位，敌方主帅 ' + (order.indexOf(guandu.opponentCommanderSeat) + 1) + ' 号位')
  await expect(page.locator('.battle-guide .battle-row span:first-child')).toHaveText(order.map((_,i) => (i + 1) + ' 号'))
})
