import { expect, test } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { loadArtwork } from '../src/art'
import { soundFor, soundNotice } from '../src/battleFeedback'
import type { BattleCue, GameSnapshot, PlayerSnapshot, RoomView } from '../src/game/protocol'
import type { Preferences } from '../src/preferences'
import { allVoices, voiceFor, type Voice } from '../src/voices'

test('桌面版偏好预览确认、格式拒绝、快捷静音与重载', async ({ page }) => {
  let ready!: () => void
  const catalog = new Promise<void>(resolve => { ready = resolve })
  await page.route('**/api/artwork', async route => { await catalog; await route.continue() })
  await page.setViewportSize({width: 390, height: 720})
  await page.goto('/')
  const open = page.getByRole('button', {name:'设置', exact:true})
  await open.click()
  const file = page.getByLabel('导入桌面版设置', {exact:true})
  const upload = (input: unknown) => file.setInputFiles({
    name: 'preferences.json', mimeType:'application/json', buffer:Buffer.from(JSON.stringify(input)),
  })
  const master = page.getByRole('switch', {name:'战斗音效'})
  const profile = () => page.evaluate(() => JSON.parse(localStorage.getItem('card.profile')!))
  await expect(master).not.toBeChecked()
  const slider = page.getByRole('slider',{name:'总音量'})
  await expect(slider).toHaveValue('40')
  await slider.fill('38')
  const initial = await profile()
  const desktop = { FormatVersion:1, SoundEnabled:true, SoundVolume:.57, MusicEnabled:true,
    VoiceEnabled:false, MotionEnabled:false, GeneralSkins:{'classic:guan-yu':'100201',unknown:'missing'},
    name:'侵入者', avatar:'unknown', music:'https://invalid.invalid/remote' }
  await upload(desktop)
  const confirmation = page.getByRole('dialog',{name:'导入桌面版设置'})
  await expect(confirmation).not.toBeVisible()
  ready()
  await expect(confirmation).toContainText('匹配皮肤 1 项 · 跳过未收录的 1 项')
  expect(await profile()).toEqual(initial)
  await confirmation.getByRole('button',{name:'确认导入'}).click()
  const prefs = await profile()
  expect(prefs).toEqual({ ...initial, effects:false, sounds:true, volume:.57, music:true, voices:false, skins:{'guan-yu':'100201'} })
  await expect(master).toBeChecked()
  await expect(slider).toHaveValue('57')
  await upload({...desktop, SoundVolume:2})
  await expect(page.getByRole('alert')).toContainText('原设置已保留')
  expect(await profile()).toEqual(prefs)
  await page.keyboard.press('Control+m')
  await expect(master).not.toBeChecked()
  await page.reload()
  await open.click()
  await expect(master).not.toBeChecked()
  await expect(slider).toHaveValue('57')
  await expect(page.getByRole('switch',{name:'武将配音'})).not.toBeChecked()
})

test('自选音频只写浏览器，切换场景、移除、无效文件和静音', async ({ page }) => {
  // Use two existing short, nonmusical project cues as local file fixtures.
  const file = (name:string) => ({ name:name+'.wav', mimeType:'audio/wav',
    buffer:readFileSync(new URL('../../CardGame.Wpf/Assets/Audio/'+name+'.wav', import.meta.url)) })
  const requests: string[] = []
  page.on('request', req => {
    if (req.method() !== 'GET' || req.url().includes('invalid.invalid')) requests.push(req.url())
  })
  await page.addInitScript(() => {
    const names = new Map<string,string>()
    const looping = new Set<HTMLMediaElement>()
    Object.defineProperty(window,'activeTracks',{get() { return [...looping].filter(p => !p.paused).length }})
    const create = URL.createObjectURL
    URL.createObjectURL = function (file) {
      const url = create(file)
      if (file instanceof File) names.set(url,file.name)
      return url
    }
    const play = HTMLMediaElement.prototype.play
    HTMLMediaElement.prototype.play = function () {
      if (this.loop && this.src.startsWith('blob:')) {
        looping.add(this)
        this.addEventListener('playing', () => {
          document.documentElement.dataset.track = names.get(this.src) + ':' + this.volume.toFixed(3)
        }, {once:true})
      }
      return play.call(this)
    }
  })
  await page.goto('/')
  const action = (name:string) => page.getByRole('button',{name,exact:true}).click()
  const html = page.locator('html')
  const count = () => page.evaluate(() => Reflect.get(window,'activeTracks') as number)
  await action('设置')
  const lobby = page.getByLabel('选择大厅音乐')
  await expect(lobby).toBeEnabled()
  await lobby.setInputFiles(file('card'))
  await expect(page.getByText('card.wav')).toBeVisible()
  await page.getByLabel('选择对局音乐').setInputFiles(file('fire'))
  await expect(page.getByText('fire.wav')).toBeVisible()
  await lobby.setInputFiles({name:'bad.wav', mimeType:'audio/wav', buffer:Buffer.from('not a wave')})
  await expect(page.getByRole('alert')).toContainText('无法读取')
  await expect(page.getByText('card.wav')).toBeVisible()
  await expect(html).not.toHaveAttribute('data-track', /wav/)
  await page.getByRole('switch',{name:'战斗音效'}).click()
  await expect(html).toHaveAttribute('data-track','card.wav:0.112')
  await action('完成')
  await action('演武场')
  await expect(html).toHaveAttribute('data-track','fire.wav:0.112')
  await expect.poll(count).toBe(1)
  await action('大厅')
  await expect(html).toHaveAttribute('data-track','card.wav:0.112')
  await page.reload()
  await action('设置')
  await expect(page.getByText('fire.wav')).toBeVisible()
  await expect(html).toHaveAttribute('data-track','card.wav:0.112')
  await page.keyboard.press('Control+m')
  await expect.poll(count).toBe(0)
  await action('移除大厅音乐')
  await expect(page.getByText('card.wav')).toHaveCount(0)
  await page.keyboard.press('Control+m')
  await action('完成')
  await action('演武场')
  await expect(html).toHaveAttribute('data-track','fire.wav:0.112')
  await action('大厅')
  await expect.poll(count).toBe(0)
  expect(requests).toEqual([])
})

test('本机场景曲目跟随牌桌切换，自选覆盖，删除后恢复，关闭音乐不再播放', async ({ page }) => {
  // Keep this regression independent of the optional local music library.
  const cue = readFileSync(new URL('../../CardGame.Wpf/Assets/Audio/card.wav', import.meta.url))
  await page.route('**/api/music', r => r.fulfill({json:{lobby:'lobby.mp3',battle:'battle.mp3'}}))
  await page.route('**/api/music/*', r => r.fulfill({contentType:'audio/wav',body:cue}))
  await page.addInitScript(() => {
    const players = new Set<HTMLMediaElement>()
    const play = HTMLMediaElement.prototype.play
    HTMLMediaElement.prototype.play = function () {
      if (this.loop) players.add(this)
      return play.call(this)
    }
    Object.defineProperty(window, 'loops', { get: () => [...players].filter(p => !p.paused && p.currentTime > 0)
      .map(p => [p.src.startsWith('blob:') ? 'custom' : new URL(p.src).pathname, +p.volume.toFixed(4)]) })
  })
  const loops = () => page.evaluate(() => Reflect.get(window,'loops'))
  const click = (name:string) => page.getByRole('button',{name,exact:true}).click()
  await page.goto('/')
  await click('设置')
  await expect(page.getByText('默认曲目 · 本机曲库')).toHaveCount(2)
  await expect(page.getByTitle('lobby.mp3')).toBeVisible()
  expect(await loops()).toEqual([])
  await page.getByRole('slider',{name:'总音量'}).fill('41')
  await page.getByRole('switch',{name:'战斗音效'}).click()
  const lobby = [['/api/music/lobby',.1148]]
  await expect.poll(loops).toEqual(lobby)
  await page.getByLabel('选择大厅音乐').setInputFiles({name:'local.wav',mimeType:'audio/wav',buffer:cue})
  await expect.poll(loops).toEqual([['custom',.1148]])
  await click('移除大厅音乐')
  await expect.poll(loops).toEqual(lobby)
  await click('完成')
  await click('演武场')
  await expect.poll(loops).toEqual([['/api/music/battle',.1148]])
  await click('大厅')
  await expect.poll(loops).toEqual(lobby)
  await click('设置')
  await page.getByRole('switch',{name:'背景音乐'}).click()
  await expect.poll(loops).toEqual([])
})

test('客机没有默认音乐时不请求主机的曲目', async ({ page }) => {
  await page.route('**/api/music', r => r.fulfill({json:{}}))
  const audio: string[] = []
  page.on('request', r => { if (r.url().includes('/api/music/')) audio.push(r.url()) })
  await page.goto('/')
  await page.getByRole('button',{name:'设置',exact:true}).click()
  await page.keyboard.press('Control+m')
  await expect(page.locator('.track-picker small')).toHaveText(['未选择','未选择'])
  await expect(page.getByRole('switch',{name:'战斗音效'})).toBeChecked()
  expect(audio).toEqual([])
})

test('公开技能按版本、皮肤和实际技能匹配，暗将及休整不泄露', async ({ baseURL }) => {
  const fetchFromServer = globalThis.fetch
  let voices: Voice[]
  try {
    globalThis.fetch = (path, init) => fetchFromServer(new URL(String(path),baseURL), init)
    await loadArtwork()
    voices = await allVoices()
  } finally { globalThis.fetch = fetchFromServer }
  const skills = [{contentId:'classic:wu-sheng', name:'武圣', id:'wu-sheng', description:''}]
  const player = {seat:1, generalId:'classic:guan-yu', isGeneralPublic:true, skills} as PlayerSnapshot
  const snapshot = {players:[player]} as GameSnapshot
  const prefs = {skins:{}} as Preferences
  const cue: BattleCue = {kind:'Skill', sourceSeat:1, targetSeats:[], sequence:7, skillId:'classic:wu-sheng',
    revision:1, label:'武圣', actorName:'关羽', nature:'Normal'}
  const voice = () => voiceFor(voices,cue,snapshot,prefs)
  expect(voice()).toMatchObject({generalKey:'guan-yu',skinId:'100201',skillName:'武圣'})
  prefs.skins = {'guan-yu':'106101'}
  expect(voice()).toBeUndefined()
  prefs.skins = {}
  cue.skillId = 'other:wu-sheng'
  expect(voice()).toBeUndefined()
  cue.skillId = 'classic:wu-sheng'
  player.isGeneralPublic = false
  expect(voice()).toBeUndefined()
  player.secondaryGeneralId = player.generalId
  player.secondarySkills = skills
  player.isSecondaryGeneralPublic = true
  expect(voice()?.generalKey).toBe('guan-yu')
  // Exercise death selection with metadata only, without substituting another recording.
  const death = { ...cue, label:'阵 亡', kind:'Death', sourceSeat:0, targetSeats:[1] }
  const binding = {...voice()!, role:'death' as const, id:'test'}
  expect(voiceFor([binding],death,snapshot,prefs)).toBe(binding)
  player.isResting = true
  expect(voiceFor([binding],death,snapshot,prefs)).toBeUndefined()
})

test('只在新决策和终局边界通知本席，火杀出牌与火焰命中分离', () => {
  const current = {room:{id:'room'}, viewerSeat:1, game:{status:'WaitingForDecision',pendingDecision:null}} as RoomView
  const prompt = (id:number, seat:number, kind:string) => ({...current, game:{...current.game,
    pendingDecision:{kind, playerSeat:seat, promptId:{value:id}}}} as RoomView)
  const next = prompt(2,1,'PlayCard')
  expect(soundNotice(current,next)).toBe('yourturn')
  expect(soundNotice(next,prompt(2,1,'PlayCard'))).toBeUndefined()
  expect(soundNotice(next,prompt(3,0,'Respond'))).toBeUndefined()
  expect(soundNotice(next,prompt(3,1,'Respond'))).toBe('prompt')
  for (const [outcome, expected] of [['Win','victory'],['Loss','defeat'],['Draw','draw']]) {
    const end = {...current, game:{...current.game,status:'Completed'}, summary:{outcome}} as RoomView
    expect(soundNotice(next,end)).toBe(expected)
    expect(soundNotice(end,end)).toBeUndefined()
  }
  expect(soundFor({kind:'Card',nature:'Fire'} as BattleCue)).toBe('card')
  expect(soundFor({kind:'Damage',nature:'Fire'} as BattleCue)).toBe('fire')
})
