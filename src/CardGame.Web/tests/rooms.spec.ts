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

// An opening tactic can grant cards immediately. For instance, a player can
// be asked about Qingjian before the other player receives their shop.
async function finishTacticAcquisition(pages: Page[]) {
  for (let n=0;n<8;n++) {
    const views=await Promise.all(pages.map(state))
    if (!views.some(v=>v.game?.wushuang?.phase==='OpeningTactic') ||
        views.some(v=>v.game?.wushuang?.canShop)) return
    const seat=views.findIndex(v=>v.game?.pendingDecision)
    expect(seat,'An unfinished tactic must have an active decision').toBeGreaterThanOrEqual(0)
    expect(views[1-seat].actions).toEqual([])
    const p=pages[seat]
    const options=p.locator(':is(.action-options,.actions) button:enabled:not(.secondary,.primary)')
    await expect(options.first()).toBeVisible()
    const decline=options.filter({hasText:/不发动|放弃|跳过/})
    const choice=await decline.count() ? decline.first() : options.first()
    const [answer]=await Promise.all([p.waitForResponse(r=>r.url().endsWith('/input')), choice.click()])
    expect((await answer.json()).accepted).toBeTruthy()
  }
  throw new Error('The opening tactic did not finish resolving')
}

for (const mode of ['activity:guandu-2023','activity:guandu-2026','activity:wenhe-2019','wushuang:solo']) {
  test(mode + ' 对抗房分开选将、私有目标与限时商店', async ({page:host,browser}) => {
    test.setTimeout(125000)
    const guest = await browser.newPage({viewport:{width:390,height:844}})
    const pages = [host,guest]
    const errors: string[] = []
    const duel = mode === 'wushuang:solo'
    try {
      for (const p of pages) {
        watch(p,errors)
        await p.emulateMedia({reducedMotion:'reduce'})
      }
      await host.goto('/')
      await button(host,'联机房间').click()
      await button(host,'创建房间').click()
      await host.getByLabel('联机玩法').selectOption(mode)
      await expect(host.getByLabel('玩家阵营')).toHaveCount(0)
      await button(host,'确认创建').click()
      await expect(host.locator('.link-badge')).toHaveText('在线')
      await guest.goto(host.url())
      await guest.getByLabel('对局昵称').fill('北辰')
      await button(guest,'加入').click()
      await button(guest,'准备').click()
      if (!duel) await button(host,'补齐 AI').click()
      await button(host,'开始对局').click()
      await expect(host.locator('.room-seat')).toHaveCount(0,{timeout:45000})
      for (let i=0;i<2;i++) {
        const views = await Promise.all(pages.map(state))
        const index = views.findIndex(v => v.game?.pendingDecision?.kind === 'SelectGeneral')
        expect(index).toBeGreaterThanOrEqual(0)
        const view = views[index]
        const p = pages[index]
        const other = views[1-index]
        expect(view.quickIdentity).toBeFalsy()
        expect(other.actions).toEqual([])
        expect(view.room.humanTeamId).toBeFalsy()
        if (mode.includes('guandu')) {
          const camp = view.game!.guanduActivity!
          expect(camp.playerTeamId).toBe(view.game!.players[view.viewerSeat].teamId)
          expect(view.actions).toHaveLength(camp.humanRole === 'Commander' ? 1 : 6)
        }
        if (mode.includes('wenhe')) expect(view.game!.wenheAspiration?.goalRank).toBe(1)
        await p.locator('.candidate').first().click()
        const [answer] = await Promise.all([
          p.waitForResponse(r=>r.url().endsWith('/input')),
          button(p,'确认出征').click(),
        ])
        expect((await answer.json()).accepted).toBeTruthy()
      }
      if (duel) {
        const bought = new Set<number>()
        for (let i=0;i<2;i++) {
          const views = await Promise.all(pages.map(state))
          const index = views.findIndex(v=>v.game!.wushuang?.canShop)
          expect(index).toBeGreaterThanOrEqual(0)
          expect(bought.has(index)).toBeFalsy()
          bought.add(index)
          const waiting = views[1-index]
          expect(waiting.actions).toEqual([])
          expect(waiting.game!.wushuang?.waitingForShop).toBeTruthy()
          expect(waiting.shopRemainingMilliseconds).toBeFalsy()
          await expect(pages[1-index].getByText('等待对手完成选择')).toBeVisible()
          const p = pages[index]
          await expect(p.locator('.market-offer img.duel-tactic').first()).toBeVisible()
          const [answer] = await Promise.all([
            p.waitForResponse(r=>r.url().endsWith('/input')),
            p.locator('.market-offer button:enabled').first().click(),
          ])
          expect((await answer.json()).accepted).toBeTruthy()
          await finishTacticAcquisition(pages)
        }
        for (const p of pages) {
          const before = await state(p)
          await button(p,'商店预览').click()
          const preview = p.getByRole('region',{name:'商店预览'})
          await expect(preview).toBeVisible()
          await expect(preview.locator('button')).toHaveCount(1)
          await button(p,'返回牌桌').click()
          expect((await state(p)).game!.revision).toBe(before.game!.revision)
        }
      }
      for (const v of await Promise.all(pages.map(state))) {
        expect(v.game!.humanSeat).toBe(v.viewerSeat)
        const enemy = v.game!.players[1-v.viewerSeat]
        expect(enemy.hand.every(card => card.publicHandOwnerSeat === enemy.seat)).toBeTruthy()
      }
      expect(errors).toEqual([])
    } finally {
      await Promise.all(pages.map(release))
      await guest.close()
    }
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
    if (views[acting].game!.turnNumber > 0) {
      const window = views[acting].decisionClock
      expect(window).toMatchObject({seat:acting, durationMilliseconds:20000})
      expect(views[1 - acting].decisionClock?.windowId).toBe(window!.windowId)
      for (const p of pages) await expect(p.locator('.decision-clock')).toBeVisible()
    }
    await button(pages[acting],'离开').click()
    await button(pages[acting],'确认离开').click()
    await expect(button(pages[acting],'快速开局')).toBeVisible()
    await expect(other.locator('.decision,.harvest.is-choosing,.outcome')).toBeVisible({timeout:15000})
    const remaining = await state(other)
    expect(remaining.seats[acting].kind).toBe('Ai')
    expect(remaining.room.humans).toBe(1)
    expect(remaining.decisionClock).toBeFalsy()
    await expect(other.locator('.decision-clock')).toHaveCount(0)
    expect(remaining.isHost).toBeTruthy()
    await other.reload()
    await expect(other.locator('.fighter')).toHaveCount(5)
    await expect(other.locator('.decision-clock')).toHaveCount(0)
    expect((await state(other)).version).toBe(remaining.version)
    expect(errors).toEqual([])
  } catch (error) {
    // Capture the live phases before releasing either seat changes the other player's screen.
    for (const page of pages) {
      const current = await state(page).catch(() => null)
      console.error({phase:current?.room.phase, prompt:current?.game?.pendingDecision?.kind,
        revision:current?.game?.revision, seats:current?.game?.players.length,
        viewed: (await page.locator('body').innerText().catch(()=> '')).slice(0,190),errors})
    }
    throw error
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
    // Up to seven AI seats can play before our first prompt. Reduced motion
    // preserves their per-card timing, including public choices and transfers.
    await expect(page.locator('.decision,.harvest.is-choosing,.outcome')).toBeVisible({timeout:30000})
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

for (const [section,mode,totalPicks] of [['协作','双人协作 2v2',2],['国战','四人国战',4]] as const) {
  test(mode+' 两个浏览器各自选将，断线回座仍按势力和座位保密', async ({page:host,browser})=>{
    test.setTimeout(110000)
    const guest=await browser.newPage({viewport:{width:390,height:844}})
    const pages=[host,guest]
    const errors:string[]=[]
    try {
      for (const page of pages) {
        watch(page,errors)
        await page.emulateMedia({reducedMotion:'reduce'})
      }
      await host.goto('/')
      await button(host,'玩法大厅').click()
      await button(host,section).click()
      await button(host,mode).click()
      await button(host,'创建联机房').click()
      await expect(host.locator('.link-badge')).toHaveText('在线')
      await guest.goto(host.url())
      await guest.getByLabel('对局昵称').fill('北辰')
      await button(guest,'加入').click()
      await button(guest,'准备').click()
      await expect(host.locator('.room-seat.Human')).toHaveCount(2)
      await button(host,'补齐 AI').click()
      await button(host,'开始对局').click()
      await host.locator('.candidate').first().waitFor({timeout:40000})
      for (let i=0;i<totalPicks;i++) {
        const views=await Promise.all(pages.map(state))
        const chooser=views.findIndex(v=>v.game?.pendingDecision?.kind==='SelectGeneral')
        expect(chooser).toBeGreaterThanOrEqual(0)
        const other=views[1-chooser]
        expect(other.game?.pendingDecision).toBeNull()
        expect(other.actions).toEqual([])
        const page=pages[chooser]
        const first=page.locator('.candidate').first()
        await expect(first).toHaveAttribute('aria-label',views[chooser].actions.find(a=>a.general)!.general!.name)
        await first.click()
        const [response]=await Promise.all([
          page.waitForResponse(r=>r.url().endsWith('/input')),
          button(page,'确认出征').click()
        ])
        expect((await response.json()).accepted).toBe(true)
      }
      await guest.reload()
      for (const p of pages) await expect(p.locator('.fighter')).toHaveCount(4)
      const [left,right]=await Promise.all(pages.map(state))
      expect(left.game!.revision).toBe(right.game!.revision)
      expect(left.cues).toEqual(right.cues)
      for (const [i,v] of [left,right].entries()) {
        expect(v.viewerSeat).toBe(i)
        expect(v.game!.humanSeat).toBe(i)
        const me=v.game!.players[i], other=v.game!.players[1-i]
        expect(me.hand.length).toBeGreaterThan(0)
        expect(other.hand).toEqual([])
        if (section==='国战') {
          expect(me.generalId).toBeTruthy()
          expect(me.secondaryGeneralId).toBeTruthy()
          expect(me.factionId).toBeTruthy()
          expect(other.generalId).toBeFalsy()
          expect(other.secondaryGeneralId).toBeFalsy()
          expect(other.factionId).toBeFalsy()
          expect(other.skills?.length ?? 0).toBe(0)
          expect(other.secondarySkills?.length ?? 0).toBe(0)
          expect(v.skillProgress?.some(s=>!s.contentId)).not.toBe(true)
        } else {
          expect(me.teamId).toBeTruthy()
          expect(other.teamId).toBeTruthy()
          expect(v.game!.players.filter(p=>p.teamId===me.teamId)).toHaveLength(2)
          expect(other.generalId).toBeTruthy()
        }
      }
      expect(errors).toEqual([])
    } finally {
      await Promise.all(pages.map(release))
      await guest.close()
    }
  })
}

test('选将版本、F1 规则与独立教学窗口不会改变原座位和待确认操作', async ({page})=>{
  test.setTimeout(90000)
  await page.goto('/')
  try {
    await button(page,'玩法大厅').click()
    await page.getByLabel('身份',{exact:true}).selectOption('Lord')
    await button(page,'开始对局').click()
    const candidates=page.locator('.candidate')
    await expect(candidates).toHaveCount(13,{timeout:50000})
    expect(await page.locator('.offer').evaluate(el=>el.scrollHeight-el.clientHeight)).toBeLessThanOrEqual(2)
    const multi=page.locator('.candidate:has(.edition-count)').first()
    if(await multi.count()) {
      await multi.click()
      await page.locator('.edition-chooser button').last().click()
    } else await candidates.first().click()
    const name=await page.locator('.draft-details h2').innerText()
    const before=await state(page)
    await page.keyboard.press('F1')
    await expect(page.getByRole('dialog')).toContainText('当前操作')
    const [lesson]=await Promise.all([
      page.context().waitForEvent('page'),
      page.getByRole('link',{name:/新窗口练习/}).click()
    ])
    await expect(lesson.locator('.lesson-link')).toHaveCount(4)
    expect(await lesson.evaluate(()=>sessionStorage.getItem('card.seat'))).toBeNull()
    await lesson.close()
    await page.keyboard.press('F1')
    await expect(page.getByRole('dialog')).toHaveCount(0)
    const after=await state(page)
    expect(after.viewerSeat).toBe(before.viewerSeat)
    expect(after.version).toBe(before.version)
    await expect(page.locator('.candidate[aria-pressed=true]')).toHaveAttribute('aria-label', name)
    const [reply]=await Promise.all([
      page.waitForResponse(r=>r.url().endsWith('/input')),
      button(page,'确认出征').click()
    ])
    expect((await reply.json()).view.game.players[before.viewerSeat].generalName).toBe(name)
  } finally {await release(page)}
})

for (const [mode,team,index] of [['activity:jiange-normal','team:wei',5],['activity:dragon-boat-2018','team:wu',4]] as const) {
  test(mode+' 的固定角色不可替换，队友直接进入正确座位并各自选将',async ({page:host,browser})=>{
    test.setTimeout(120000)
    const guest=await browser.newPage({viewport:{width:390,height:844}})
    const pages=[host,guest]
    const errors:string[]=[]
    for (const p of pages) {
      watch(p,errors)
      await p.emulateMedia({reducedMotion:'reduce'})
    }
    try {
      await host.goto('/')
      await button(host,'联机房间').click()
      await button(host,'创建房间').click()
      await host.getByLabel('联机玩法').selectOption(mode)
      await host.getByLabel('玩家阵营').selectOption(team)
      await button(host,'确认创建').click()
      await expect(host.locator('.room-seat.fixed')).toHaveCount(6)
      await expect(host.locator('.remove-ai')).toHaveCount(0)
      await expect(host.locator('.seat-add')).toHaveCount(1)
      await button(host,'补齐 AI').click()
      await expect(host.locator('.remove-ai')).toHaveCount(1)
      await button(host,'移除 AI '+(index+1)).click()
      await expect(host.locator('.seat-add')).toHaveCount(1)
      await guest.goto(host.url())
      await guest.getByLabel('对局昵称').fill('云中')
      await button(guest,'加入').click()
      await expect(guest.locator('.room-seat.Human')).toHaveCount(2)
      const waiting=await state(guest)
      expect(waiting.viewerSeat).toBe(index)
      expect(waiting.room.humanTeamId).toBe(team)
      expect(waiting.seats.filter(s=>!s.fixedAi).map(s=>s.seat)).toEqual([0,index])
      await button(guest,'准备').click()
      await button(host,'开始对局').click()
      await expect(host.locator('.candidate').first()).toBeVisible({timeout:50000})
      await draft(pages)
      await expect(guest.locator('.fighter.self')).toHaveAttribute('data-fx-seat',String(index))
      const views=await Promise.all(pages.map(state))
      expect(views[0].version).toBe(views[1].version)
      for (const view of views) {
        expect(view.game!.players[view.viewerSeat].teamId).toBe(team)
        expect(view.game!.players[view.viewerSeat===0 ? index : 0].hand).toEqual([])
        expect(view.game!.players.filter(p=>p.isHuman).map(p=>p.seat)).toEqual([0,index])
      }
      expect(errors).toEqual([])
    } finally {
      await Promise.all(pages.map(release))
      await guest.close()
    }
  })
}
