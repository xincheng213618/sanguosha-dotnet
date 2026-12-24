import { expect, test, type Page } from '@playwright/test'
import { action, player, room } from './fixtures.ts'
import type { RoomInput } from '../src/game/protocol.ts'

async function hand(page: Page) {
  const view = room([action('slash-1', 'Slash', [1], [1]), action('slash-4', 'Slash', [1], [4]), action('end', 'EndPlay')])
  view.room.id = '808080'
  view.game!.players = ['guan-yu','cao-cao','zhao-yun','zhou-yu','lu-bu'].map((id,i) => ({
    ...player(i), generalId: 'classic:' + id, generalName: ['关羽','曹操','赵云','周瑜','吕布'][i],
  }))
  const sent: RoomInput[] = []
  await page.route('**/api/rooms/quick', route => route.fulfill({json: {
    connection: {roomId:view.room.id, seat:0, token:'a'.repeat(64)}, view,
  }}))
  await page.route('**/api/rooms/808080', route => route.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.route('**/api/rooms/808080/input', route => {
    sent.push(route.request().postDataJSON())
    return route.fulfill({json:{view, accepted:true, error:null}})
  })
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.goto('/')
  await page.getByRole('button', { name:'快速开局' }).click()
  const face = (seat: number) => page.locator('[data-fx-seat="' + seat + '"] .face')
  const slash = page.locator('.hand-card[data-card-id="1"]')
  await expect(slash).toHaveClass(/playable/)
  return { slash, face, sent }
}

test('拖牌只预选服务器列出的座位，拖出或按 Esc 保留原选择', async ({page}) => {
  const {slash, face, sent} = await hand(page)
  const line = page.locator('.aim-guide')
  async function drag(seat: number) {
    const source = (await slash.boundingBox())!
    const target = (await face(seat).boundingBox())!
    await page.mouse.move(source.x + 10, source.y + 20)
    await page.mouse.down()
    await page.mouse.move(target.x + target.width / 2, target.y + target.height / 2, {steps:9})
    await expect(line).toBeVisible()
  }
  await drag(2)
  await expect(line).not.toHaveClass(/locked/)
  await page.mouse.up()
  await expect(slash).toHaveAttribute('aria-pressed','false')
  await drag(4)
  await expect(line).toHaveClass(/locked/)
  await page.mouse.up()
  await expect(line).toHaveCount(0)
  await expect(face(4)).toHaveAttribute('aria-pressed','true')
  await drag(1)
  await page.keyboard.press('Escape')
  await page.mouse.up()
  await expect(line).toHaveCount(0)
  await expect(face(4)).toHaveAttribute('aria-pressed','true')
  await drag(1)
  await page.mouse.up()
  await expect(face(1)).toHaveAttribute('aria-pressed','true')
  expect(sent).toHaveLength(0)
  await page.getByRole('button', {name:'出牌',exact:true}).click()
  await expect.poll(() => sent.length).toBe(1)
  expect(sent[0].actionId).toBe('slash-1')
})

test('竖屏触控上拖选中目标，抬手后不会再切换手牌', async ({browser}) => {
  const context = await browser.newContext({hasTouch:true,isMobile:true,viewport:{width:390,height:844}})
  try {
    const page = await context.newPage()
    const {slash,face,sent} = await hand(page)
    const cdp = await context.newCDPSession(page)
    const source = (await slash.boundingBox())!
    const end = (await face(4).boundingBox())!
    const from = {x:source.x+10,y:source.y+25}
    const to = {x:end.x+end.width/2,y:end.y+end.height/2}
    await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[from]})
    await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[{x:from.x,y:from.y-38}]})
    await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[to]})
    await expect(page.locator('.aim-guide.locked')).toBeVisible()
    await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]})
    await expect(page.locator('.aim-guide')).toHaveCount(0)
    await expect(slash).toHaveAttribute('aria-pressed','true')
    await expect(face(4)).toHaveAttribute('aria-pressed','true')
    expect(sent).toHaveLength(0)
  } finally { await context.close() }
})
