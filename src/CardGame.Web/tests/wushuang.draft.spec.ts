import { test, expect, type Page, type Locator } from '@playwright/test'
import type { JoinRoomResult, RoomConnection, RoomReply } from '../src/game/protocol'

const button = (page:Page,name:string) => page.getByRole('button',{name,exact:true})
const seats = new WeakMap<Page,RoomConnection>()
test.afterEach(async ({page}) => {
  const seat = seats.get(page)
  if (seat) await page.request.delete('/api/rooms/' + seat.roomId + '/member',
    {headers:{Authorization:'Bearer ' + seat.token}})
})

async function enter(page:Page,quick:boolean) {
  await page.emulateMedia({reducedMotion:'reduce'})
  const response = await page.request.post(quick ? '/api/rooms/quick' : '/api/rooms', {
    data:{name:'单骑选将',playerName:'单骑选将',modeId:'wushuang:solo',confirmOpeningHand:quick,manualDiscard:true},
  })
  expect(response.ok()).toBeTruthy()
  const {connection,view} = await response.json() as JoinRoomResult
  seats.set(page,connection)
  await page.addInitScript(seat => sessionStorage.setItem('card.seat',JSON.stringify(seat)),connection)
  await page.goto('/')
  if (!quick) {
    await button(page,'补齐 AI').click()
    await button(page,'开始对局').click()
  }
  await expect(page.locator('.ws-draft')).toBeVisible({timeout:20000})
  return view
}

async function submit(page:Page,action:Locator) {
  const [response] = await Promise.all([
    page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/input')),
    action.click(),
  ])
  const result = await response.json() as RoomReply
  expect(result.accepted,result.error ?? '操作没有被接受').toBeTruthy()
  return result.view
}

async function noOverlap(cards:Locator) {
  await expect(cards.first()).toBeVisible()
  expect(await cards.evaluateAll(nodes => {
    const rectangles = nodes.map(n => n.getBoundingClientRect())
    return rectangles.every((r,i) => r.width > 0 && r.height > 0 &&
      rectangles.slice(i+1).every(s => s.top >= r.bottom || r.top >= s.bottom || s.left >= r.right || r.left >= s.right))
  })).toBeTruthy()
}

test('单骑直达页先展示设置，确认开局后刷新仍留在同一席的手气卡界面',async ({page}) => {
  const quick = (url:string) => url.endsWith('/api/rooms/quick')
  const creations:string[] = []
  page.on('request',r => { if (quick(r.url()) && r.method() === 'POST') creations.push(r.url()) })
  await page.goto('/#wushuang')
  await expect(page.getByRole('checkbox',{name:'手气卡（单人）'})).toBeChecked()
  expect(creations).toHaveLength(0)
  const [response] = await Promise.all([
    page.waitForResponse(r => quick(r.url()) && r.request().method() === 'POST'),
    button(page,'开始对局').click(),
  ])
  const {connection,view} = await response.json() as JoinRoomResult
  seats.set(page,connection)
  expect(view.room.modeId).toBe('wushuang:solo')
  await page.locator('.ws-picks .candidate:enabled').first().click()
  const deployed = await submit(page,button(page,'确认出征'))
  expect(deployed.game!.pendingDecision?.kind).toBe('OpeningHand')
  await expect(page.locator('.ws-opening')).toBeVisible()
  expect(new URL(page.url()).hash).toBe('')
  await page.reload()
  await expect(button(page,'确定起手牌')).toBeEnabled()
  await expect(page.locator('.game-nav')).toContainText(connection.roomId)
  expect(creations).toHaveLength(1)
})

test('单骑选将保留原候选，查将和换牌均只提交选中的操作',async ({page}) => {
  const view = await enter(page,true)
  const first = view.game!.wushuang!.firstNormalSeat === view.viewerSeat
  await expect(page.locator('.ws-offers [role=status]')).toContainText(first ? '先手' : '后手')
  const picks = page.locator('.ws-picks .candidate')
  const names = () => picks.evaluateAll(els => els.map(el => el.getAttribute('aria-label')))
  const original = await names()
  expect(original[0]).toBe(view.actions.find(a => a.general)?.general?.name)
  await page.keyboard.press('1')
  await expect(picks.first()).toHaveAttribute('aria-pressed','true')
  await button(page,'武将详情').click()
  await expect(page.getByRole('dialog')).toContainText(original[0]!)
  await page.keyboard.press('Escape')
  await expect(picks.first()).toHaveAttribute('aria-pressed','true')
  await submit(page,button(page,'自选武将'))
  await button(page,'下一页武将').click()
  await expect(button(page,'上一页武将')).toBeEnabled()
  await submit(page,button(page,'返回候选'))
  await expect(picks).toHaveCount(original.length)
  expect(await names()).toEqual(original)
  await submit(page,button(page,'自选武将'))
  const search = page.getByRole('searchbox',{name:'搜索武将或技能'})
  await page.keyboard.press('Control+f')
  await expect(search).toBeFocused()
  await search.fill('不存在的技能名')
  await button(page,'没有匹配的武将，清空筛选').click()
  await button(page,'蜀').click()
  await button(page,'标准').click()
  await search.fill('武圣')
  await button(page,'关羽').click()
  await expect(page.locator('.ws-inspect')).toContainText('武圣')
  const deployed = await submit(page,button(page,'确认出征'))
  expect(deployed.game!.players[deployed.viewerSeat].generalId).toBe('classic:guan-yu')
  expect(deployed.game!.pendingDecision?.kind).toBe('OpeningHand')
  await expect(page.locator('.ws-opening aside strong')).toHaveText(first ? '4' : '5')
  const firstCard = page.locator('.hand-card.playable').first()
  const originalId = Number(await firstCard.getAttribute('data-card-id'))
  await firstCard.click({position:{x:12,y:22}})
  const swap = page.locator('.ws-swap .action-options button').first()
  const replacement = (await swap.getAttribute('aria-label'))!
  await page.getByRole('searchbox',{name:'搜索换入牌名'}).fill(replacement.slice(3))
  const changed = await submit(page,button(page,replacement))
  expect(changed.game!.players[changed.viewerSeat].hand.some(c => c.id === originalId)).toBeFalsy()
  await submit(page,button(page,'重新发牌'))
  await button(page,'按牌名换牌').click()
  await button(page,'取消换牌').click()
  const accepted = await submit(page,button(page,'确定起手牌'))
  expect(accepted.game!.pendingDecision?.kind).not.toBe('OpeningHand')
})

test('单骑房间只能查阅公开将池，保留私有候选且不经过手气卡',async ({page}) => {
  await enter(page,false)
  const posted:string[] = []
  page.on('request',r => { if (r.url().endsWith('/input')) posted.push(r.postDataJSON().actionId) })
  await expect(button(page,'自选武将')).toHaveCount(0)
  const first = page.locator('.ws-picks .candidate').first()
  const name = await first.getAttribute('aria-label')
  await first.click()
  await button(page,'查看将池').click()
  await expect(page.locator('.ws-pool')).toContainText('仅供查阅')
  await expect(button(page,'确认出征')).toHaveCount(0)
  await page.getByRole('searchbox',{name:'搜索武将或技能'}).fill('关羽')
  await button(page,'关羽').click()
  await expect(page.getByRole('dialog')).toContainText('武圣')
  await button(page,'关闭').click()
  await button(page,'返回候选').click()
  await expect(first).toHaveAttribute('aria-label',name!)
  await expect(first).toHaveAttribute('aria-pressed','true')
  expect(posted).toEqual([])
  const accepted = await submit(page,button(page,'确认出征'))
  expect(accepted.game!.pendingDecision?.kind).not.toBe('OpeningHand')
  await expect(page.locator('.ws-opening,.ws-swap')).toHaveCount(0)
})

test('单骑候选和方形将池均完整显示势力、体力和姓名，选中后不被确认按钮遮挡',async ({page}) => {
  await enter(page,true)
  async function checkFaces(cards:Locator,ratio:number) {
    await expect(cards.first()).toBeVisible()
    for (const size of [{width:320,height:568},{width:1920,height:1080}]) {
      await page.setViewportSize(size)
      expect(await cards.evaluateAll((nodes,ratio) => nodes.filter(card => {
        const box = card.getBoundingClientRect()
        const image = card.querySelector('img')!
        if (Math.abs(box.width / box.height - ratio) > .01 || getComputedStyle(image).objectFit !== 'cover') return true
        const marks = [...card.querySelectorAll('strong,.ws-hp,b,small')].map(el => el.getBoundingClientRect())
        // Reserve the same frame inset on all four edges, even on a tall card.
        const inset = box.width * .05
        if (marks.length < 3 || marks.some(r => !r.width || !r.height || r.left < box.left + inset ||
            r.top < box.top + inset || r.right > box.right - inset || r.bottom > box.bottom - inset)) return true
        const deploy = card.closest('article')?.querySelector('.deploy')
        if (deploy) marks.push(deploy.getBoundingClientRect())
        return marks.some((a,i) => marks.slice(i+1).some(b =>
          a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top))
      }).map(card => card.getAttribute('aria-label')),ratio)).toEqual([])
    }
  }
  const picks = page.locator('.ws-picks .candidate')
  await picks.first().click()
  await checkFaces(picks,5/7)
  await submit(page,button(page,'自选武将'))
  await button(page,'群').click()
  const pool = page.locator('.ws-grid .candidate')
  await expect(pool.first().locator('strong')).toHaveText('群')
  await expect(pool.first().getByRole('img')).toHaveAccessibleName(/^体力 [1-9]/)
  await checkFaces(pool,1)
})

test('单骑窄屏候选、将池和起手操作不挤压或互相遮挡',async ({page}) => {
  const sizes = [{width:320,height:568},{width:390,height:844},{width:667,height:375}]
  await page.setViewportSize(sizes[0])
  await enter(page,true)
  for (const size of sizes) {
    await page.setViewportSize(size)
    await noOverlap(page.locator('.ws-picks .candidate'))
    await expect(button(page,'自选武将')).toBeInViewport()
  }
  await submit(page,button(page,'自选武将'))
  for (const size of sizes) {
    await page.setViewportSize(size)
    await noOverlap(page.locator('.ws-grid .candidate'))
    await expect(button(page,'确认出征')).toBeInViewport()
  }
  await page.getByRole('searchbox',{name:'搜索武将或技能'}).fill('关羽')
  await button(page,'关羽').click()
  await submit(page,button(page,'确认出征'))
  for (const size of sizes) {
    await page.setViewportSize(size)
    await expect(button(page,'确定起手牌')).toBeInViewport()
    await button(page,'按牌名换牌').click()
    await noOverlap(page.locator('.ws-swap .action-options button'))
    await expect(page.locator('.hand-card').first()).toBeInViewport()
    await button(page,'取消换牌').click()
  }
})
