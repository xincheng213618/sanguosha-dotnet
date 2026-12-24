import { expect, test } from '@playwright/test'
import { action, room } from './fixtures'
import type { BattleCue, RoomView } from '../src/game/protocol'

test('AI 长段能补回开头、暂停、单步与跳过，演出控制不提交命令', async ({page}) => {
  const id = '903253'
  const first = room([action('end','EndPlay')])
  first.room.id = id
  const token = '4'.repeat(64)
  const sends: string[] = []
  const reads: number[] = []
  const cues: BattleCue[] = Array.from({length:90}, (_,i) => ({
    sequence: i + 1, revision:16, kind:'Turn', sourceSeat:i % 2, targetSeats:[],
    label:'回合 ' + (i+1), actorName:'席' + i % 2, nature:'Normal',
  }))
  let current = first
  let push!: (view: RoomView) => void
  await page.emulateMedia({reducedMotion:'no-preference'})
  await page.addInitScript(data => sessionStorage.setItem('card.seat',JSON.stringify(data)), {roomId:id,seat:0,token})
  page.on('request', r => { if (r.method() === 'POST') sends.push(r.url()) })
  await page.route('**/api/rooms/' + id, route => route.fulfill({json:current}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => {
    push = v => { current = v; ws.send(JSON.stringify(v)) }
    push(first)
  }))
  await page.route('**/cues?*', async route => {
    const query = new URL(route.request().url()).searchParams
    expect(route.request().headers()['authorization']).toBe('Bearer ' + token)
    const through = Number(query.get('through'))
    reads.push(through)
    await route.fulfill({json:cues.slice(Number(query.get('after')),through)})
  })
  await page.goto('/')
  await expect(page.locator('.fx-host canvas')).toHaveCount(1)
  await expect(page.locator('.decision')).toBeVisible()
  const next = structuredClone(first)
  next.version++
  next.game!.revision++
  next.game!.pendingDecision!.revision = next.game!.revision
  next.game!.pendingDecision!.promptId.value++
  next.cues = cues.slice(-64)
  push(next)
  const button = (name: string) => page.getByRole('button',{name,exact:true})
  await button('暂停演出').click()
  await expect(button('继续演出')).toBeVisible()
  await expect.poll(() => reads).toEqual([26])
  const number = async () => Number((await page.locator('.latest').textContent())!.split(' ')[1])
  await button('单步演出').click()
  const n = await number()
  expect(n).toBeGreaterThan(0)
  expect(n).toBeLessThan(27)
  await button('单步演出').click()
  await expect(page.locator('.latest')).toHaveText('回合 ' + (n+1))
  await button('四倍速演出').click()
  await expect.poll(number).toBeGreaterThan(n+1)
  await button('跳过演出').click()
  await expect(page.locator('.latest')).toHaveText('回合 90')
  await expect(page.locator('.decision')).toBeVisible()
  expect(sends).toEqual([])
})
