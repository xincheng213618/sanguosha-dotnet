import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, Backpack, BookOpen, Bot, Coins, Download, FolderOpen, LoaderCircle, RefreshCw, Save, Upload } from 'lucide-react'
import { CampaignBattle } from '../Battle'
import { portrait } from '../art'
import { Fullscreen, Modal } from '../Controls'
import { rememberMatch } from '../history'
import type { Profile } from '../preferences'
import { Journey, JourneyError, command, download, read, report, upload } from './api'
import { Book } from './Book'
import { Gate, Prepare, candidates } from './Departure'
import { canVisitMarket, ExpeditionScreen } from './Map'
import { Inventory, TacticAtlas } from './Inventory'
import { tacticsFor } from './Rewards'
import { Market } from './Market'
import type { Act, Available, JourneyView, Overlay, SaveKind, Selection, Setup } from './protocol'
import './shanhe.css'

const files = { campaign: '征程存档', codex: '山河册' }
function Archives({ view, busy, close, restore }: {
  view: JourneyView; busy: boolean; close: () => void; restore: (kind: SaveKind, file: File) => void
}) {
  const [pending, choose] = useState<{ kind: SaveKind; file: File }>()
  return <Modal title="存档管理" close={close}>
    <div className="sh-files">
      <p>进度自动保存在这台服务器，按浏览器身份分开。更换设备或清理浏览器数据前，请分别导出两个文件。</p>
      <small>可以导入原桌面版的 JSON 存档。战斗中断后，从关卡重新挑战。</small>
      {(Object.keys(files) as SaveKind[]).map(kind => {
        const exists = kind === 'codex' ? view.hasCodex : view.hasSave
        return <div key={kind}>
          <h3>{files[kind]}</h3>
          <small>shanhe-{kind}.json　·　至多 {kind === 'codex' ? 2 : 32} MB</small>
          <div className="tools">
            {exists && <a className="secondary" href={download(kind)} download><Download size={16}/>导出</a>}
            <label className="secondary"><Upload size={16}/>导入
              <input type="file" accept="application/json,.json" aria-label={'导入' + files[kind]}
                disabled={busy || !!view.battle} onChange={event => {
                  const file = event.target.files?.[0]
                  event.target.value = ''
                  if (file) choose({ kind, file })
                }}/>
            </label>
          </div>
        </div>
      })}
      {view.battle && <small>请先结束战斗再导入存档。</small>}
    </div>
    {pending && <Modal title={'导入' + files[pending.kind]} close={() => choose(undefined)}>
      <p>用「{pending.file.name}」替换当前{files[pending.kind]}？建议先导出原进度。</p>
      <button className="primary wide" disabled={busy}
        onClick={() => { restore(pending.kind, pending.file); choose(undefined) }}>确认导入</button>
    </Modal>}
  </Modal>
}

export function Shanhe({ profile, close }: { profile: Profile; close: () => void }) {
  const [setup, setSetup] = useState<Setup>()
  const [view, setView] = useState<JourneyView>()
  const [reload, retry] = useState(0)
  const [selection, select] = useState<Selection>({ edition: '', difficulty: 1 })
  const [available, allow] = useState<Available>()
  const [roster, setRoster] = useState<Setup['generals']>([])
  const [screen, visit] = useState<'gate' | 'prepare' | 'run'>('gate')
  const [panel, show] = useState<Overlay | 'book'>(null)
  const [busy, wait] = useState(false)
  const [error, fail] = useState('')
  const [auto, pilot] = useState(false)
  const [saved, note] = useState('')
  const version = useRef('')
  const active = useRef(false)
  const run = view?.run
  const battle = useMemo(() => {
    const value = view?.battle
    if (!value?.game || !run?.tactics.length || !setup) return value
    const shanheTactics = tacticsFor(run, setup, available)
    const players = value.game.players.map(player => player.seat === value.viewerSeat ? { ...player, shanheTactics } : player)
    return { ...value, game: { ...value.game, players } }
  }, [view?.battle, run, setup, available])
  const game = battle?.game
  const combat = !!game && screen === 'run'
  const complete = battle?.room.phase === 'Completed'
  const settingUp = game?.status === 'AwaitingHumanOpeningHand'

  useEffect(() => {
    if (screen !== 'gate') return
    const book = new Image()
    book.fetchPriority = 'low'
    book.src = '/art/shanhe-codex-book.png'
    void book.decode().catch(() => {})
    for (const hero of roster) {
      const src = portrait(hero.id, profile.prefs.skins, hero.portraitKey)
      if (!src.startsWith('/art/lobby-')) {
        const image = new Image()
        image.src = src
      }
    }
  }, [roster, screen, profile.prefs.skins])

  useEffect(() => {
    window.scrollTo(0, 0)
  }, [screen, run?.phase, run?.currentNodeId, combat])

  useEffect(() => {
    if (!saved) return
    const timer = window.setTimeout(() => note(''), 2600)
    return () => window.clearTimeout(timer)
  }, [saved])

  useEffect(() => {
    if (screen !== 'run' || !run || complete || panel) return
    const key = (event: KeyboardEvent) => {
      if (event.key !== 'F5' || event.ctrlKey || event.shiftKey || event.altKey || event.metaKey) return
      event.preventDefault()
      if (!event.repeat && !active.current) void save()
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  })

  function apply(next: JourneyView) {
    version.current = next.version
    setView(next)
    if (next.run && (screen === 'run' || next.run.campaignId !== view?.run?.campaignId)) {
      const { edition, difficulty } = next.run
      select(old => old.edition === edition && old.difficulty === difficulty ? old : { edition, difficulty })
    }
    if (!next.battle || next.battle.room.phase === 'Completed') pilot(false)
    if (next.run?.buying || next.battle?.room.phase === 'Completed') show(null)
  }

  useEffect(() => {
    const abort = new AbortController()
    fail('')
    Promise.all([read<Setup>('/setup', abort.signal), read<JourneyView>('', abort.signal)]).then(([catalog, next]) => {
      if (abort.signal.aborted) return
      setSetup(catalog)
      setRoster(candidates(catalog.generals))
      apply(next)
      if (next.run) visit('run')
      else select({ edition: catalog.editions.find(item => item.source)?.id ?? catalog.editions[0].id, difficulty: 1 })
    }).catch(e => { if (!abort.signal.aborted) fail(report(e)) })
    return () => abort.abort()
  }, [reload])

  useEffect(() => {
    if (!selection.edition) return
    const abort = new AbortController()
    allow(undefined)
    const query = new URLSearchParams({ edition: selection.edition, difficulty: String(selection.difficulty) })
    read<Available>('/available?' + query, abort.signal).then(allow)
      .catch(e => { if (!abort.signal.aborted) fail(report(e)) })
    return () => abort.abort()
  }, [selection])

  useEffect(() => {
    if (battle?.summary) void rememberMatch(battle.summary)
  }, [battle?.summary])

  async function execute(request: () => Promise<JourneyView>) {
    if (active.current) return
    active.current = true
    wait(true)
    fail('')
    try {
      const result = await request()
      apply(result)
      return result
    } catch (e) {
      pilot(false)
      if (e instanceof JourneyError && e.status === 409) {
        const next = await read<JourneyView>('').catch(() => null)
        if (next) { show(null); apply(next); visit(next.run ? 'run' : 'gate') }
        fail(next ? report(e) + ' 已同步最新状态。' : report(e))
      } else fail(report(e))
    } finally {
      active.current = false
      wait(false)
    }
  }
  const act: Act = request => execute(() => command(version.current, request))
  useEffect(() => {
    if (!combat || complete || busy || panel || error || !game || (!auto && game.status !== 'Running')) return
    // Pause while hidden. Coming back must finish any pending automatic
    // steps, even when the player was making their own decisions.
    let task: number | undefined
    const schedule = () => {
      window.clearTimeout(task)
      if (document.hidden) { pilot(false); return }
      task = window.setTimeout(() => {
        if (!document.hidden) void act({ operation: 'bot' })
      }, auto && profile.prefs.effects ? 360 : 40)
    }
    document.addEventListener('visibilitychange', schedule)
    schedule()
    return () => {
      window.clearTimeout(task)
      document.removeEventListener('visibilitychange', schedule)
    }
  }, [auto, combat, complete, busy, panel, error, game, profile.prefs.effects])

  if (!setup || !view || !selection.edition) return <main className="sh-loading">
    <h1>山河图</h1>
    {error ? <><p>{error}</p><button className="primary" onClick={() => retry(v => v + 1)}>重新载入</button></> :
      <p><LoaderCircle className="spin" size={17}/> 正在展开山河长卷</p>}
    <button className="text-button" onClick={close}><ArrowLeft size={18}/>返回大厅</button>
  </main>

  const openBook = () => show('book')
  const dismiss = () => show(null)
  const gate = () => { pilot(false); dismiss(); visit('gate') }
  const resume = async () => {
    const savedRun = view.run || (await act({ operation: 'resume' }))?.run
    if (savedRun) {
      select({ edition: savedRun.edition, difficulty: savedRun.difficulty })
      visit('run')
    }
  }
  const start = async (id: string, rank: number) => {
    if (await act({ operation: 'start', id, rank, ...selection, overwrite: view.hasSave })) {
      setRoster(candidates(setup.generals))
      visit('run')
    }
  }
  const restore = async (kind: SaveKind, file: File) => {
    const next = await execute(() => upload(version.current, kind, file))
    if (next) {
      dismiss()
      if (kind === 'campaign') visit('run')
    }
  }
  const finish = async () => {
    const next = await act({ operation: 'dismiss' })
    if (next) dismiss()
  }
  const save = async () => {
    if (await act({ operation: 'save' })) note(combat ? '已保存关卡进度，离线后可从本关重新挑战。' : '已保存征程。')
  }
  const market = () => { pilot(false); show('market') }
  const build = () => { pilot(false); show('build') }
  const sync = async () => {
    const next = await execute(() => read<JourneyView>(''))
    if (!next) return
    dismiss()
    if (!next.run) gate()
    if (!available) select({ ...selection })
  }
  const issue = view.codexIssue || view.saveIssue
  const inRun = screen === 'run' && !!run
  return <Journey.Provider value={{ view, profile, setup, busy, act, available, selection }}>
    {combat && battle && game && run ?
      <CampaignBattle key={battle.room.id} view={battle} game={game} profile={profile}
        submit={input => act({ operation: 'input', input })} busy={busy || auto}
        error={error || view.battleWarning || ''} dismiss={() => fail('')}
        onBack={() => { pilot(false); if (complete) void finish(); else show('retreat') }}
        onFinish={finish} controls={<div className="sh-live-tools">
          {saved && <span className="sh-saved" role="status">{saved}</span>}
          {!complete && <>
            <button className="icon sh-live-save" aria-label="保存进度" title="保存进度" disabled={busy} onClick={save}><Save/></button>
            {run.liveMarket && <button className="icon" disabled={settingUp || run.buying || busy}
              title={settingUp ? '确认起手牌后可进入集市' : '集市 · ' + run.gold + ' 铜币'}
              aria-label="战中集市" onClick={market}><Coins/></button>}
            <button className="icon" aria-label="行囊" title="行囊" onClick={build}><Backpack/></button>
            <button className="icon" aria-pressed={auto} title={auto ? '停止托管' : '托管'}
              aria-label={auto ? '停止托管' : '托管'} onClick={() => pilot(!auto)}><Bot/></button>
          </>}
        </div>}/> :
      <main className={'shanhe sh-' + screen + '-scene'} aria-busy={busy}>
        <header className="sh-header">
          <button className="text-button" onClick={screen === 'gate' ? close : gate} disabled={busy}>
            <ArrowLeft/>{screen === 'gate' ? '返回大厅' : '山河图'}</button>
          <div className="tools">
            {inRun && run.phase !== 'Map' && canVisitMarket(run) &&
              <button className="icon" aria-label="集市" title="集市" onClick={market}><Coins/></button>}
            {inRun && <button className="icon" aria-label="行囊" title="行囊" onClick={build}><Backpack/></button>}
            {inRun && run.phase !== 'Won' && run.phase !== 'Lost' && <button className="sh-link sh-quit"
              onClick={() => show('end')}>结束征程</button>}
            {inRun && <button className="icon" aria-label="保存进度" title="保存进度" disabled={busy} onClick={save}><Save/></button>}
            {screen !== 'gate' && <button className="icon" aria-label="山河册" title="山河册" onClick={openBook}><BookOpen/></button>}
            <button className="icon" title="存档管理" aria-label="存档管理" onClick={() => show('files')}><FolderOpen/></button>
            <button className="icon" title="同步进度" aria-label="同步进度" onClick={sync} disabled={busy}><RefreshCw className={busy ? 'spin' : ''}/></button>
            <Fullscreen/>
          </div>
        </header>
        {saved && <span className="sh-saved" role="status">{saved}</span>}
        {issue && <button className="sh-banner" onClick={() => show('files')}>{issue}　管理存档</button>}
        {view.settlementPending && <button className="sh-banner" disabled={busy}
          onClick={() => act({ operation: 'settle' })}>图册结算尚未完成，点击重试</button>}
        {inRun ? <ExpeditionScreen run={run} leave={gate} build={build} market={market} book={openBook}/> :
          screen === 'prepare' ? <Prepare roster={roster} setSelection={select} book={openBook}
            atlas={() => show('atlas')} start={start} cancel={gate}/> :
          <Gate prepare={() => visit('prepare')} change={select} refreshRoster={() => setRoster(candidates(setup.generals))}
            resume={resume} book={openBook} atlas={() => show('atlas')}/>}
      </main>}
    {panel === 'book' && <Book close={dismiss}/>}
    {panel === 'atlas' && <Modal title="战法图鉴" close={dismiss} size="sh-market-dialog"><TacticAtlas/></Modal>}
    {panel === 'files' && <Archives view={view} busy={busy} close={dismiss} restore={restore}/>}
    {panel === 'market' && run && <Modal title={combat ? '战中集市' : '行军集市'} close={dismiss} size="sh-bazaar-dialog"><Market run={run}/></Modal>}
    {panel === 'build' && run && <Modal title="征程行囊" close={dismiss} size="large"><Inventory run={run}/></Modal>}
    {panel === 'end' && <Modal title="结束征程" close={dismiss}>
      <p>立即结算本次征程？结算后无法继续这次征程。</p>
      <button className="primary wide" disabled={busy} onClick={async () => {
        if (await act({ operation: 'end' })) dismiss()
      }}>确认结束</button>
    </Modal>}
    {panel === 'retreat' && <Modal title="返回地图" close={dismiss}>
      <p>退出当前挑战会放弃本场战斗和战中购买。仍可从此关重新挑战。</p>
      <button className="primary wide" disabled={busy} onClick={async () => {
        if (await act({ operation: 'retreat' })) dismiss()
      }}>退出当前挑战</button>
      <button className="secondary wide" disabled={busy} onClick={async () => {
        if (await act({ operation: 'retreat' })) close()
      }}>保存进度并退出</button>
      <button className="secondary wide" onClick={dismiss}>继续战斗</button>
      <div className="bar sh-exit-options">
        <button className="sh-link" disabled={busy} onClick={gate}>暂离战斗</button>
        <button className="sh-link" disabled={busy} onClick={() => show('end')}>结束征程</button>
      </div>
    </Modal>}
    {error && (!combat || panel || complete) && <Modal title="操作未完成" close={() => fail('')}>
      <p role="alert">{error}</p><button className="secondary wide" onClick={sync}>同步进度</button>
    </Modal>}
  </Journey.Provider>
}
