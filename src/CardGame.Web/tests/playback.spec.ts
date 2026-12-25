import { expect, test, type Page } from '@playwright/test'
import { action, card, room } from './fixtures'
import { liveSequence } from '../src/effects/timeline'
import type { BattleCue, RoomView } from '../src/game/protocol'

function event(sequence: number, kind = 'Turn'): BattleCue {
  return { sequence, revision:16, kind, sourceSeat:sequence % 2, targetSeats:[],
    label:'回合 ' + sequence, actorName:'席' + sequence % 2, nature:'Normal' }
}

async function liveRoom(page: Page, mode: 'default' | 'off' | 'reduced' = 'default') {
  const id = '903253'
  const first = room([action('end','EndPlay')])
  first.room.id = id
  first.game!.players[1].isHuman = false
  const token = '4'.repeat(64)
  const sends: string[] = []
  let current = first
  let push!: (view: RoomView) => void
  await page.emulateMedia({reducedMotion:mode === 'reduced' ? 'reduce' : 'no-preference'})
  if (mode === 'off') await page.addInitScript(() => localStorage.setItem('card.profile',JSON.stringify({effects:false})))
  await page.addInitScript(data => sessionStorage.setItem('card.seat',JSON.stringify(data)), {roomId:id,seat:0,token})
  page.on('request', r => { if (r.method() === 'POST') sends.push(r.url()) })
  await page.route('**/api/rooms/' + id, route => route.fulfill({json:current}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => {
    push = v => { current = v; ws.send(JSON.stringify(v)) }
    push(first)
  }))
  await page.goto('/')
  await expect(page.locator('.fx-host canvas')).toHaveCount(mode === 'default' ? 1 : 0)
  await expect(page.locator('.decision')).toBeVisible()
  await expect.poll(() => !!push).toBe(true)
  function update(cues: BattleCue[], hp = 3, delayMilliseconds?: number) {
    const next = structuredClone(current)
    next.version++
    next.game!.revision++
    next.game!.players[0].hp = hp
    next.game!.pendingDecision!.revision = next.game!.revision
    next.game!.pendingDecision!.promptId.value++
    next.cues = cues.slice(-64)
    if (delayMilliseconds != null) next.decisionClock = {
      seat:0, windowId:next.version, durationMilliseconds:20000, remainingMilliseconds:20000, delayMilliseconds,
    }
    push(next)
  }
  function refresh(delayMilliseconds?: number) {
    const next = structuredClone(current)
    next.version++
    if (next.decisionClock && delayMilliseconds != null) next.decisionClock.delayMilliseconds = delayMilliseconds
    push(next)
  }
  return { token, sends, update, refresh }
}

const plays = ['Slash','Dodge','FireAttack','Alcohol','Duel','Peach'].map((cardKind,i) => ({
  ...event(i+1,i === 1 ? 'Response' : 'Card'), sourceSeat:1, cardKind, targetSeats:[0], label:'第' + (i+1) + '张',
}))
const aiSeats = new Set([1])

test('八人五谷按每位领取者留足时间，穿插无懈和下一张牌时也保持原顺序', () => {
  const ai = new Set([1,2,3,4,5,6,7])
  const draft: BattleCue[] = [
    {...plays[0],cardKind:'FiveGrains'},
    {...event(2,'PublicReveal'),sourceSeat:-1,harvest:{stage:'Open',key:2}},
    ...Array.from({length:8},(_,seat):BattleCue => ({
      ...event(seat+3,'CardTransfer'),sourceSeat:-1,targetSeats:[seat],harvest:{stage:'Pick',slot:seat,key:2},
    })),
    {...event(11,'PublicReveal'),sourceSeat:-1,harvest:{stage:'Close',key:2}},
    {...plays[0],sequence:12},
  ]
  const { beats, rate, contact } = liveSequence(draft,0,true,{aiSeats:ai})
  expect(beats.map(b=>b.cue)).toEqual(draft)
  expect(beats[1].impact/rate).toBeCloseTo(.6)
  expect((beats[2].impact - beats[1].impact)/rate).toBeCloseTo(.42)
  for (let seat=0; seat<8; seat++)
    expect((beats[seat+3].impact - beats[seat+2].impact)/rate).toBeCloseTo(seat ? .6 : .42)
  expect(beats[11].start).toBeGreaterThanOrEqual(beats[10].impact)
  expect(contact/rate).toBeCloseTo(.6 + .42*2 + .6*7 + .6)
  const stopped = draft.with(5,{...plays[1],sequence:6,cardKind:'Nullification'})
  const online = liveSequence(stopped,0,true,{aiSeats:ai,budgetSeconds:3})
  expect(online.beats.map(b=>b.cue)).toEqual(stopped)
  expect(online.contact/online.rate).toBeCloseTo(3)
  expect(online.beats.every((beat,i) => !i || beat.impact >= online.beats[i-1].impact)).toBe(true)
})

test('锦囊命中与目标牌离场分开发生，连续拆牌逐个结算', () => {
  const cues: BattleCue[] = [
    {...plays[0],cardKind:'Dismantlement'},
    {...event(2,'CardDiscard'),sourceSeat:0,originSeat:1,originZone:'Equipment',publicCardId:5},
    {...event(3,'CardDiscard'),sourceSeat:0,originSeat:1,originZone:'Hand'},
    {...plays[0],sequence:4,cardKind:'Snatch'},
    {...event(5,'CardTransfer'),sourceSeat:0,originSeat:1,targetSeats:[1],originZone:'Hand'},
  ]
  const {beats,rate,contact} = liveSequence(cues,0,true,{aiSeats})
  expect(beats.map(b=>b.cue)).toEqual(cues)
  expect(beats[1].start/rate).toBeCloseTo(.6)
  expect((beats[2].impact-beats[1].impact)/rate).toBeCloseTo(.5)
  expect(beats[3].start/rate).toBeCloseTo(1.6)
  expect(beats[4].start/rate).toBeCloseTo(2.2)
  expect(contact/rate).toBeCloseTo(2.7)
})

test('AI 连出与响应都逐张停留，只有联机倒计时的过渡时间会限制总长', () => {
  for (const local of [true,false]) {
    const {beats,rate,contact} = liveSequence(plays,0,local,{aiSeats})
    expect(beats.map(b=>b.cue)).toEqual(plays)
    for (let i = 1; i < beats.length; i++)
      expect((beats[i].impact - beats[i-1].impact) / rate).toBeCloseTo(0.6)
    expect(contact / rate).toBeCloseTo(0.6 * plays.length)
    const timed = liveSequence(plays,0,local,{aiSeats,budgetSeconds:1.23})
    expect(timed.beats.map(b=>b.cue)).toEqual(plays)
    expect(timed.contact / timed.rate).toBeCloseTo(1.23)
  }
  const hit = {...event(3,'Damage'), hpDelta:-1, remainingHp:2}
  const human = {...plays[3],sourceSeat:0}
  const sequence = liveSequence([plays[0],plays[1],hit,human,plays[4]],0,true,{aiSeats})
  const times = sequence.beats.map(b=>b.impact / sequence.rate)
  expect(times[2]).toBeGreaterThan(times[1])
  expect(times[2]).toBeLessThan(times[3])
  expect(times[3] - times[1]).toBeCloseTo(0.6)
  expect(times[4] - times[3]).toBeCloseTo(0.35)
  const chain = Array.from({length:7},(_,i)=>({...hit, sequence:i+2, targetSeats:[i+1]}))
  const multi = liveSequence([plays[0], ...chain, {...plays[2], sequence:9}],0,true,{aiSeats})
  expect(multi.rate).toBe(liveSequence([plays[0]],0,true).rate)
  expect(multi.beats).toHaveLength(9)
  expect((multi.beats[8].impact - multi.beats[0].impact) / multi.rate).toBeCloseTo(0.6)
})

test('先亮转换技，再出酒和杀，扣血后留出看清结果的时间', () => {
  const skill = {...event(1,'Skill'),skillId:'huomo',label:'活墨'}
  const hit = {...event(4,'Damage'),hpDelta:-2,remainingHp:1}
  const drinkCard = {...plays[3],sequence:2}
  const attack = {...plays[0],sequence:3}
  const {beats, rate, contact} = liveSequence([skill, drinkCard, attack, hit],0,true,{aiSeats})
  expect(beats.map(b => b.cue.kind)).toEqual(['Skill','Card','Card','Damage'])
  const [show, drink, slash, damage] = beats.map(b => b.impact / rate)
  expect(drink - show).toBeCloseTo(0.45)
  expect(slash - drink).toBeCloseTo(0.6)
  expect(damage - slash).toBeGreaterThan(0.16)
  expect(contact / rate - damage).toBeGreaterThan(0.2)
})

test('放弃闪后的首个伤害先于后续出牌，AI 换回合先摸牌再出牌', () => {
  const damage = {...event(1,'Damage'),targetSeats:[0],hpDelta:-1,remainingHp:2}
  const cues = [damage, {...plays[5],sequence:2}, {...event(3,'Recovery'),hpDelta:1,remainingHp:3},
    {...plays[3],sequence:4}, {...plays[0],sequence:5}]
  const chain = liveSequence(cues,0,true,{aiSeats})
  expect(chain.beats.map(b=>b.cue.kind)).toEqual(['Damage','Card','Recovery','Card','Card'])
  expect((chain.beats[1].start - chain.beats[0].impact) / chain.rate).toBeGreaterThan(0.3)
  const draw = {...event(2,'Draw'), sourceSeat:1, drawCount:2}
  const turn = liveSequence([event(1),draw,{...plays[0],sequence:3}],0,true,{aiSeats})
  expect((turn.beats[2].impact - turn.beats[1].impact) / turn.rate).toBeCloseTo(0.3)
  expect(turn.contact / turn.rate).toBeCloseTo(0.9)
})

test('活墨把武器当酒时，桌面保留实体花色点数并显示酒名', async ({page}) => {
  const {update} = await liveRoom(page,'off')
  const weapon = {...card(18,'CixiongDoubleSwords'),displayName:'雌雄双股剑'}
  update([{...plays[3],sequence:1,label:'酒',publicCard:weapon}])
  const face = page.locator('.played .card-face[data-kind="Alcohol"]')
  await expect(face).toHaveAccessibleName('酒')
  await expect(face.locator('.face-name')).toHaveText('酒')
  await expect(face.locator('.rank img').first()).toHaveAttribute('src',/black_9\.png/)
  await expect(face.locator('.rank img').last()).toHaveAttribute('src',/suit-spade\.png/)
})

for (const mode of ['default','off','reduced'] as const) {
  test('AI 逐张出牌，房间版本刷新不中断，特效选择与系统偏好分开保存 · ' + mode, async ({page}) => {
    const {sends, update, refresh} = await liveRoom(page,mode)
    update(plays)
    for (const play of plays) {
      await page.waitForFunction(label => document.querySelector('.latest')?.textContent?.includes(label),
        play.label, {polling:30, timeout:2000})
      if (play === plays[0]) refresh()
    }
    await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
    expect(sends).toEqual([])
    await page.getByRole('button',{name:'设置',exact:true}).click()
    await expect(page.getByRole('switch',{name:'战斗特效'})).toBeChecked({checked:mode !== 'off'})
    await page.emulateMedia({reducedMotion:'no-preference'})
    await expect(page.locator('.fx-host canvas')).toHaveCount(mode === 'off' ? 0 : 1)
  })
}

test('联机逐牌只用剩余过渡时间，来不及播放的快照直接交还操作', async ({page}) => {
  const {update, sends, refresh} = await liveRoom(page,'off')
  const timer = page.getByRole('timer',{name:'你的操作剩余时间'})
  update(plays,3,700)
  await expect(page.locator('.decision')).toHaveCount(0)
  await expect(timer).toHaveText('20 秒',{timeout:1400})
  await expect(page.locator('.latest')).toContainText('第6张')
  const late = plays.map(p => ({...p, sequence:p.sequence + plays.length, label:'补发' + p.label}))
  update([...plays,...late],3,0)
  await expect(page.locator('.latest')).toContainText('补发第6张',{timeout:900})
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  const more = plays.map(p => ({...p, sequence:p.sequence + plays.length * 2, label:'继续' + p.label}))
  update([...plays,...late,...more],3,2100)
  await expect(page.locator('.decision')).toHaveCount(0)
  refresh(0)
  await expect(page.locator('.latest')).toContainText('继续第6张',{timeout:900})
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  expect(sends).toEqual([])
})

test('联机只发动技能和造成伤害时也保留演出，剩余时间从命中后开始', async ({page}) => {
  const {update, sends} = await liveRoom(page)
  update([event(1,'Skill'),{...event(2,'Damage'), sourceSeat:1, targetSeats:[0],hpDelta:-1,remainingHp:2}],2,350)
  await expect(page.locator('.decision')).toHaveCount(0)
  await expect(page.getByRole('timer',{name:'你的操作剩余时间'})).toHaveText('20 秒')
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','2')
  expect(sends).toEqual([])
})

test('长段 AI 不等补读即可出牌，较晚的战报只补缺口', async ({page}) => {
  const {token, sends, update} = await liveRoom(page)
  const cues = Array.from({length:90}, (_,i) => event(i + 1))
  let release!: () => void
  const waiting = new Promise<void>(resolve => { release = resolve })
  const reads: number[] = []
  await page.route('**/cues?*', async route => {
    const query = new URL(route.request().url()).searchParams
    expect(route.request().headers()['authorization']).toBe('Bearer ' + token)
    const through = Number(query.get('through'))
    reads.push(through)
    await waiting
    await route.fulfill({json:cues.slice(Number(query.get('after')),through)})
  })
  update(cues)
  try {
    await expect.poll(() => reads).toEqual([26])
    await expect(page.locator('.latest')).toHaveText('回合 90', {timeout:2000})
    await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
    update([...cues,event(91)])
    await expect(page.locator('.latest')).toHaveText('回合 91')
  } finally { release() }

  await page.getByRole('button',{name:'战报',exact:true}).click()
  const rows = page.locator('.journal .log p')
  await expect(rows).toHaveCount(91)
  await expect(rows.first()).toContainText('回合 91')
  await expect(rows.last()).toContainText('回合 1')
  await expect(page.locator('.latest')).toHaveText('回合 91')
  expect(sends).toEqual([])
})

test('新批次替换未完成的演出，读档后旧战报回包不会混入当前桌', async ({page}) => {
  const {sends, update} = await liveRoom(page)
  const cues = Array.from({length:90}, (_,i) => event(i + 1, 'Skill'))
  let release!: () => void
  const waiting = new Promise<void>(resolve => { release = resolve })
  await page.route('**/cues?*', async route => {
    await waiting
    await route.fulfill({json:cues.slice(0,26)})
  })
  const request = page.waitForRequest('**/cues?*')
  const response = page.waitForResponse('**/cues?*')
  update(cues, 2)
  await request
  try {
    update([...cues, event(91)], 1)
    await expect(page.locator('.latest')).toHaveText('回合 91')
    await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','1')
    update([{...event(1),label:'新对局'}])
    await expect(page.locator('.latest')).toHaveText('新对局')
  } finally { release() }
  await (await response).finished()
  await page.getByRole('button', {name:'战报',exact:true}).click()
  await expect(page.locator('.journal .log p')).toHaveCount(1)
  await expect(page.locator('.journal .log p')).toContainText('新对局')
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','3')
  expect(sends).toEqual([])
})

test('浏览器暂停绘制时仍能回到本席操作', async ({page}) => {
  await page.addInitScript(() => {
    const frame = requestAnimationFrame.bind(window)
    window.requestAnimationFrame = run =>
      document.documentElement?.hasAttribute('data-stop-drawing') ? 0 : frame(run)
  })
  const {sends, update} = await liveRoom(page)
  await page.evaluate(() => document.documentElement.setAttribute('data-stop-drawing',''))
  update([event(1,'Skill'),event(2,'Skill'),event(3,'Skill'),event(4)], 2)
  await page.waitForFunction(() => document.querySelector('.fighter.self')?.getAttribute('data-hp') === '2' &&
    document.querySelector('.latest')?.textContent === '回合 4' && !!document.querySelector('.decision'),
    undefined, { polling:50, timeout:2000 })
  expect(sends).toEqual([])
})

test('首帧晚于本席还手时保留火杀命中，恢复绘制不会再结算一次', async ({page}) => {
  await page.addInitScript(() => {
    const frame = requestAnimationFrame.bind(window)
    window.requestAnimationFrame = run => frame(function resume(time) {
      if (document.documentElement?.hasAttribute('data-stop-drawing')) frame(resume)
      else run(time)
    })
  })
  const {sends, update} = await liveRoom(page)
  await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => {
    document.documentElement.setAttribute('data-stop-drawing','')
    resolve()
  })))
  update([
    {...event(1,'Card'), cardKind:'FireSlash', targetSeats:[0], nature:'Fire'},
    {...event(2,'Damage'), sourceSeat:1, targetSeats:[0], nature:'Fire', hpDelta:-1, remainingHp:2},
  ], 2)
  await page.waitForFunction(() => document.querySelector('.fighter.self')?.getAttribute('data-hp') === '2' &&
    !!document.querySelector('.decision'), undefined, {polling:20, timeout:1800})
  await page.evaluate(() => document.documentElement.removeAttribute('data-stop-drawing'))
  await page.waitForFunction(() => !!document.querySelector<HTMLElement>('.fighter.self [data-fx-portrait]')?.style.translate,
    undefined, {polling:15, timeout:1500})
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await page.getByRole('button',{name:'战报',exact:true}).click()
  await expect(page.locator('.journal .log p')).toHaveCount(2)
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','2')
  expect(sends).toEqual([])
})

test('实战只有动画开关，关闭立即同步，重新启用不会重播旧命中', async ({page}) => {
  const {sends, update} = await liveRoom(page)
  await page.getByRole('button',{name:'设置',exact:true}).click()
  const toggle = page.getByRole('switch',{name:'战斗特效'})
  await expect(toggle).toBeChecked()
  await expect(page.getByText('演出速度',{exact:true})).toHaveCount(0)
  const cues = Array.from({length:14},(_,i)=>event(i+1,'Skill'))
  cues.push({...event(15,'Damage'),targetSeats:[0],hpDelta:-1,remainingHp:2,label:'-1'})
  update(cues, 2)
  await expect(page.locator('.decision')).toHaveCount(0)
  await expect(page.locator('.playback, [aria-label="本机演出控制"], [aria-label="演出进度"]')).toHaveCount(0)
  await toggle.click()
  await expect(page.locator('.fx-host canvas')).toHaveCount(0)
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','2')
  await expect(page.locator('.decision')).toHaveCount(1)
  update([...cues,event(16)], 2)
  await expect(page.locator('.latest')).toHaveText('回合 16')
  await toggle.click()
  await expect(page.locator('.fx-host canvas')).toHaveCount(1)
  await page.getByRole('button',{name:'完成',exact:true}).click()
  await expect(page.getByRole('button',{name:'结束出牌'})).toBeEnabled()
  await expect(page.locator('.latest')).toHaveText('回合 16')
  await expect(page.locator('.fighter.self')).toHaveAttribute('data-hp','2')
  expect(sends).toEqual([])
})

test('本席命中点先于粒子消散，连续技能只合并中间画面，五谷领取次序保留', () => {
  const strike = [{...event(1,'Card'),cardKind:'ThunderSlash'},event(2,'Damage')]
  const {beats,rate,contact} = liveSequence(strike, 0, true)
  expect(beats[0].impact).toBeLessThan(beats[1].impact)
  expect(contact).toEqual(beats[1].impact)
  expect(contact).toBeLessThan(beats[1].end)
  expect(contact/rate).toBeLessThanOrEqual(0.361)

  // A mixed opening leads the first action by the requested wall-clock
  // duration without changing the contact gap or playback speed.
  const opening = liveSequence(strike,0,true,{leadSeconds:0.38})
  expect(opening.rate).toBe(rate)
  expect(opening.beats[0].start / rate).toBeCloseTo(0.38)
  expect((opening.contact - contact) / rate).toBeCloseTo(0.38)

  const cues = Array.from({length:64},(_,i)=>event(i+1,'Skill'))
  cues[0] = {...event(1,'Card'),sourceSeat:0,cardKind:'Duel'}
  const long = liveSequence(cues,0,true)
  expect(long.beats.length).toBeLessThanOrEqual(4)
  expect(long.beats[0].cue).toBe(cues[0])
  expect(long.beats.flatMap(beat=>beat.group ?? [beat.cue])).toEqual(cues)
  expect(long.contact/long.rate).toBeLessThanOrEqual(0.361)

  const draft: BattleCue[] = [
    {...event(1,'PublicReveal'),harvest:{stage:'Open',key:1}},
    {...event(2,'CardTransfer'),harvest:{stage:'Pick',key:1}},
    {...event(3,'CardTransfer'),harvest:{stage:'Pick',key:1}},
    {...event(4,'PublicReveal'),harvest:{stage:'Close',key:1}},
  ]
  const picks = liveSequence(draft,0,false)
  expect(picks.beats.map(b=>b.cue)).toEqual(draft)
  expect((picks.beats[3].impact - picks.beats[2].impact) / picks.rate).toBeGreaterThanOrEqual(.4)
})
