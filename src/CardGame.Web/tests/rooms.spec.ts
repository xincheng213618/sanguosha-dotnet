import { test, expect, type Page } from '@playwright/test'
import type { RoomConnection, RoomView } from '../src/game/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact:true })
async function state(page: Page) {
  return page.evaluate(async () => {
    const seat: RoomConnection = JSON.parse(sessionStorage.getItem('card.seat')!)
    const response = await fetch('/api/rooms/' + seat.roomId, {headers:{Authorization:'Bearer ' + seat.token}})
    if (!response.ok) throw Error('Failed to read own seat: ' + response.status)
    return response.json() as Promise<RoomView>
  })
}
async function release(page: Page) {
  await page.evaluate(async () => {
    const connection: RoomConnection | null = JSON.parse(sessionStorage.getItem('card.seat') || 'null')
    if (connection) await fetch('/api/rooms/' + connection.roomId + '/member', {
      method:'DELETE', headers:{Authorization:'Bearer ' + connection.token},
    })
  }).catch(() => {})
}
async function draft(pages: Page[]) {
  // The lord may have to pick before anyone else sees their candidates.
  for (let i = 0; i < pages.length; i++) {
    const picker = await Promise.any(pages.map(async p => {
      await p.locator('.candidate').first().waitFor({state:'visible',timeout:15000})
      return p
    }))
    await picker.locator('.candidate').first().click()
    await button(picker,'确认出征').click()
    await expect(picker.locator('.draft')).toHaveCount(0)
  }
}
function watch(page: Page, errors: string[]) {
  page.on('pageerror', e => errors.push(e.message))
  page.on('response', r => {
    if (r.status() >= 400) errors.push(new URL(r.url()).pathname + ': ' + r.status())
  })
  page.on('websocket', ws => {
    if (ws.url().includes('/stream') && new URL(ws.url()).search) errors.push('Stream URL has a query')
  })
}

test('双浏览器建房、邀请、回座、按席选将、公开同步与 AI 接管', async ({page: host, browser}) => {
  const guest = await browser.newPage({viewport:{width:1100,height:680}})
  const errors: string[] = []
  const pages = [host, guest]
  for (const page of pages) {
    watch(page, errors)
    await page.emulateMedia({reducedMotion:page === host ? 'no-preference' : 'reduce'})
  }
  try {
    await host.goto('/')
    await button(host,'五人身份').click()
    await button(host,'联机房间').click()
    await host.getByLabel('对局昵称').fill('东风')
    await button(host,'创建房间').click()
    await button(host,'确认创建').click()
    await expect(host.locator('.link-badge')).toHaveText('在线')
    const invite = new URL(host.url())
    expect(invite.search).toMatch(/^\?room=\d{6}$/)
    await guest.goto(invite.href)
    await expect(guest.getByRole('textbox',{name:'房间号'})).toHaveValue(invite.searchParams.get('room')!)
    await guest.getByLabel('对局昵称').fill('北辰')
    await button(guest,'加入').click()
    await expect(guest.locator('.link-badge')).toHaveText('在线')
    await expect(host.locator('.room-seat.Human')).toHaveCount(2)
    await button(host,'补齐 AI').click()
    await expect(guest.locator('.room-seat.Ai')).toHaveCount(3)
    await expect(button(host,'开始对局')).toBeDisabled()
    await button(guest,'准备').click()
    await expect(button(host,'开始对局')).toBeEnabled()
    await guest.reload()
    await expect(button(guest,'取消准备')).toBeVisible()
    await expect(guest.locator('.link-badge')).toHaveText('在线')
    expect((await state(guest)).viewerSeat).toBe(1)
    await button(host,'开始对局').click()
    await expect(host.locator('.fx-host canvas')).toHaveCount(1, {timeout:12000})
    await expect(guest.locator('.fx-host canvas')).toHaveCount(0)
    await draft(pages)
    await expect(host.locator('.fighter')).toHaveCount(5)
    await expect(guest.locator('.fighter')).toHaveCount(5)
    const views = await Promise.all(pages.map(state))
    expect(views[0].game?.revision).toBe(views[1].game?.revision)
    expect(views[0].cues).toEqual(views[1].cues)
    // The slower viewer can finish its own animation without delaying a seat
    // using reduced motion. They must converge on the same public totals.
    await expect(host.locator('.skip')).toHaveCount(0, {timeout:15000})
    for (const p of views[0].game!.players) {
      for (const page of pages)
        await expect(page.locator('[data-fx-seat="' + p.seat + '"]')).toHaveAttribute('data-hp',String(p.hp))
    }
    for (const [i,view] of views.entries()) {
      expect(view.viewerSeat).toBe(i)
      expect(view.game?.seed).toBeNull()
      for (const p of view.game!.players) {
        if (p.seat === i) {
          await expect(pages[i].locator('.hand-card')).toHaveCount(p.hand.length)
          await expect(pages[i].locator('.fighter.self')).toHaveAttribute('data-fx-seat',String(i))
        } else {
          if (!p.viewerCanUseHand) expect(p.hand.every(card => card.publicHandOwnerSeat === p.seat)).toBeTruthy()
          if (!p.isRoleRevealed) expect(p.role).toBeNull()
        }
      }
      if (!view.game?.pendingDecision) expect(view.actions).toEqual([])
    }
    const acting = views.findIndex(view => !!view.actions.length)
    expect(acting).toBeGreaterThanOrEqual(0)
    const other = pages[1 - acting]
    await button(pages[acting],'离开').click()
    await button(pages[acting],'确认离开').click()
    await expect(button(pages[acting],'快速开局')).toBeVisible()
    await expect(other.locator('.decision,.outcome')).toBeVisible({timeout:15000})
    const remaining = await state(other)
    expect(remaining.seats[acting].kind).toBe('Ai')
    expect(remaining.room.humans).toBe(1)
    expect(remaining.isHost).toBeTruthy()
    await other.reload()
    await expect(other.locator('.fighter')).toHaveCount(5)
    expect((await state(other)).version).toBe(remaining.version)
    expect(errors).toEqual([])
  } finally {
    await Promise.all(pages.map(release))
    await guest.close()
  }
})

test('快速局在禁用 WebSocket 时可轮询并恢复，能完成一次真实决策', async ({page}) => {
  await page.routeWebSocket('**/stream', ws => ws.close())
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.goto('/')
  await button(page,'标准').click()
  try {
    await button(page,'快速开局').click()
    await expect(page.locator('.link-badge')).toHaveText('轮询中',{timeout:10000})
    const before = await state(page)
    const response = await page.request.get('/api/rooms')
    expect((await response.json()).find((r:{id:string}) => r.id === before.room.id)).toBeUndefined()
    expect(before.room.modeId).toBe('identity:lan-8')
    await draft([page])
    await expect(page.locator('.decision,.outcome')).toBeVisible()
    const view = await state(page)
    expect(view.game!.revision).toBeGreaterThan(before.game!.revision)
    await page.reload()
    await expect(page.locator('.fighter')).toHaveCount(8)
    await expect(page.locator('.link-badge')).toHaveText('轮询中')
    expect((await state(page)).version).toBe(view.version)
    await button(page,'离开').click()
    await button(page,'确认离开').click()
    await expect(button(page,'快速开局')).toBeVisible()
    expect(await page.evaluate(() => sessionStorage.getItem('card.seat'))).toBeNull()
  } finally { await release(page) }
})
