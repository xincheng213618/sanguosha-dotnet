import { useEffect, useState, type ReactNode } from 'react'
import { ArrowLeft, CircleHelp, Flag, Layers, ScrollText } from 'lucide-react'
import { phases } from './art'
import { AudioMenu } from './AudioMenu'
import { ErrorNote, Fullscreen, Modal, Settings } from './Controls'
import { BattleRules, BattleStatus } from './BattleStatus'
import { BattleMarket, Countdown } from './BattleMarket'
import { useDecisionClock } from './DecisionClock'
import { BattleAdvice } from './BattleAdvice'
import { Draft, Prompt } from './BattleChoices'
import { Rules } from './Library'
import { HistoryPanel, MatchStats } from './MatchStats'
import { DisconnectedSeats, LinkBadge, type LobbyProps } from './Lobby'
import { centerCards } from './game/visible'
import { useLiveTable } from './useEffects'
import { useDecision } from './game/useDecision'
import { affiliation, displaySeat, orderedPlayers, seatTitle, victory } from './game/board'
import { useHandOrder, usePublicLog } from './game/useTableTools'
import { Journal } from './BattleTools'
import type { GameSnapshot, RoomInput, RoomView } from './game/protocol'
import type { Profile } from './preferences'
import { Table } from './Table'
import { openingLead, useDuelOpening } from './DuelSkills'
import { DuelResult } from './wushuang/DuelResult'
import './wushuang/Duel.css'

function Result({game, view, close, leave, error, campaign}: {
  game: GameSnapshot; view: RoomView; close: () => void; leave: () => void; error: string; campaign: boolean
}) {
  const [history,showHistory] = useState(false)
  return <Modal title="战局已定" close={close} size={view.summary ? 'battle-result' : ''}>
    <div className="outcome">{victory(game, view.room)}</div>
    {view.summary ? <MatchStats entry={view.summary}/> : orderedPlayers(game).map(p => <div className="result" key={p.seat}>
      <b>{displaySeat(p.seat, game.tableOrder)} · {seatTitle(p, view.viewerSeat, game.tableOrder)}</b>
      <span>{affiliation(p, view.viewerSeat, game, view.room) || '未公开'}</span>
      <small>{p.isResting ? '休整' : p.isAlive ? '存活' : '阵亡'}</small>
    </div>)}
    {error && <p className="problem">{error}</p>}
    <div className="row">
      {!campaign && <button className="secondary" onClick={()=>showHistory(true)}>对局战绩</button>}
      <button className="primary grow" onClick={leave}>{campaign ? '继续' : '返回大厅'}</button>
    </div>
    {history && <HistoryPanel close={()=>showHistory(false)}/>}
  </Modal>
}

interface BattleOptions {
  view: RoomView
  game: GameSnapshot
  tools?: ReactNode
  hideExit?: boolean
  banner?: ReactNode
  onExit?: () => void
}

interface BattleControls extends BattleOptions {
  profile: Profile
  submit: (command: RoomInput) => void
  busy: boolean
  error: string
  dismiss?: () => void
  onFinish: () => void
  session?: LobbyProps['session']
}

export function Battle({session, ...props}: LobbyProps & BattleOptions) {
  return <BattleSurface {...props} session={session} submit={session.submit} busy={session.busy}
    error={session.error} dismiss={session.dismiss} onFinish={props.onExit ?? session.leave}/>
}

type CampaignProps = Omit<BattleControls, 'session' | 'tools' | 'onExit'> & { onBack: () => void; controls?: ReactNode }
export function CampaignBattle({onBack, controls, ...props}: CampaignProps) {
  return <BattleSurface {...props} onExit={onBack} tools={controls}/>
}

function BattleSurface({session, profile, view, game, submit, busy, error, dismiss, onFinish, onExit,
  tools, banner, hideExit}: BattleControls) {
  const { prefs } = profile
  const opening = useDuelOpening(game, prefs.effects && session?.status !== 'offline')
  const { host, table, playing, failed, skipPlayback } = useLiveTable(view, game, prefs, session?.connection, opening ? openingLead : 0)
  const clock = useDecisionClock(view)
  const d = useDecision(view, submit, busy || playing || !!session?.uncertain || session?.status === 'offline', prefs)
  const me = game.players.find(p => p.seat === view.viewerSeat)!
  const localKey = view.room.id + '/' + view.viewerSeat
  const hand = useHandOrder(localKey,table.players.find(p => p.seat === view.viewerSeat)?.hand ?? me.hand)
  const log = usePublicLog(localKey,table.log)
  const draft = d.prompt?.kind === 'SelectGeneral'
  const duel = view.room.modeId === 'wushuang:solo'
  const openingHand = duel && d.prompt?.kind === 'OpeningHand'
  const [panel, setPanel] = useState<'journal' | 'exit' | 'rules' | 'status' | 'preview' | null>(null)
  const canPreview = !!game.wushuang?.canPreview && !playing && view.room.phase === 'Playing'
  const preview = canPreview && panel === 'preview'
  const shop = d.shopActions.length || preview ? game.wushuang : undefined
  const [foldedWindow, fold] = useState<number>()
  const foldable = !preview && shop?.phase === 'Shopping'
  const folded = foldable && (playing || foldedWindow === shop.windowId)
  function openShop() {
    if (playing) skipPlayback()
    fold(undefined)
  }
  const [summary, setSummary] = useState(true)
  const finished = !playing && view.room.phase === 'Completed'
  const choosing = !playing && game.status === 'AwaitingHumanGeneralSelection'
  const current = table.players.find(p => p.seat === table.current)
  function close() { setPanel(null) }
  useEffect(() => { if (panel === 'preview' && !canPreview) close() }, [canPreview, panel])
  useEffect(() => { setPanel(p => p === 'preview' ? null : p) }, [game.revision])
  useEffect(() => {
    function key(event: KeyboardEvent) {
      if (event.isComposing || event.defaultPrevented) return
      const focus = event.target instanceof HTMLElement ? event.target : null
      const typing = !!focus?.closest('input,select,textarea,[contenteditable=true]')
      if (event.repeat) {
        if (!typing && ['Enter','Escape',' ','F1'].includes(event.key)) event.preventDefault()
        return
      }
      if (event.ctrlKey && !event.altKey && event.key.toLowerCase() === 'm' && !typing) {
        event.preventDefault()
        profile.update({sounds:!prefs.sounds})
        return
      }
      if (event.key === 'F1' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        if (panel === 'rules' || !document.querySelector('dialog[open]')) {
          event.preventDefault()
          setPanel(panel === 'rules' ? null : 'rules')
        }
        return
      }
      if (document.querySelector('dialog[open]')) return
      if (event.key === 'Escape' && panel === 'journal') {
        event.preventDefault()
        close()
        document.querySelector<HTMLButtonElement>('.journal-button')?.focus()
        return
      }
      if (!typing && !draft && !event.ctrlKey && !event.altKey && !event.metaKey &&
          event.key.toLowerCase() === 'l') {
        event.preventDefault()
        setPanel(panel === 'journal' ? null : 'journal')
        return
      }
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'f') {
        const field = document.querySelector<HTMLInputElement>(panel === 'journal' ? '.log-filter input' : '.draft-filter input,.choice-filter input')
        if (field) { event.preventDefault(); field.focus(); field.select() }
        return
      }
      if (typing) {
        if (event.key === 'ArrowDown' && focus?.closest('.draft-filter,.choice-filter')) {
          event.preventDefault()
          document.querySelector<HTMLButtonElement>('.candidate:enabled,.action-options button:enabled')?.focus()
        }
        return
      }
      if (shop && event.key === 'Escape') {
        if (panel) close()
        else if (foldable) folded ? openShop() : fold(shop.windowId)
        return
      }
      if (d.aiming) {
        if (event.key === 'Escape') d.finishAim()
        if (event.key === 'Enter' || event.key === ' ') event.preventDefault()
        return
      }
      if (event.key === 'Escape') { if (panel) close(); else d.clear(); return }
      if (d.disabled || !d.prompt || shop || panel) return
      const chosen = focus?.matches('.candidate[aria-pressed=true],.edition-chooser [aria-pressed=true],.hand-card[aria-pressed=true],.face[aria-pressed=true]')
      if (event.key === 'Enter' && (event.ctrlKey || !(focus instanceof HTMLButtonElement) || chosen)) {
        event.preventDefault()
        if (event.ctrlKey) d.endPlay()
        else if (!d.canConfirm) document.querySelector<HTMLButtonElement>('.action-options [data-hand-slot]')?.focus()
        else if (d.selectedAction?.kind !== 'Recast') d.confirm()
      } else if (/^[1-9]$/.test(event.key) && !event.ctrlKey && !event.altKey && !event.metaKey) {
        const index = Number(event.key) - 1
        if (!draft && hand.cards[index] && d.availableCards.includes(hand.cards[index].id)) {
          event.preventDefault()
          d.selectCard(hand.cards[index].id)
          document.querySelectorAll<HTMLButtonElement>('.hand-card')[index]?.focus()
        }
      }
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  })

  const waiting = clock && !d.prompt && view.decisionClock?.seat != null
    ? table.players.find(p => p.seat === view.decisionClock?.seat) : undefined
  const opponentClock = waiting && waiting.seat !== view.viewerSeat && !choosing && !shop && !playing && !finished ? clock : null
  const controls = playing || shop ? null
    : table.harvest && (!d.prompt || d.prompt.kind === 'SelectHarvestCard') ? (opponentClock ? null : clock)
    : finished ? <button className="primary" onClick={() => setSummary(true)}>查看战果</button>
    : choosing ? <p className="waiting-action">等待其他玩家选将</p>
    : game.wushuang?.waitingForShop && !d.prompt ? <p className="waiting-action">等待对手完成选择</p>
    : <Prompt key={d.prompt?.promptId.value} d={d} me={{...me,hand:hand.cards}} game={game}
        clock={opponentClock ? null : clock} waiting={waiting && seatTitle(waiting,view.viewerSeat,game.tableOrder)}
        shownId={centerCards(table).find(c => c.kind === 'PublicReveal')?.publicCard?.id}
        advice={d.prompt?.kind === 'PlayCard' && session?.connection &&
          <BattleAdvice seat={session.connection} revision={game.revision} disabled={d.disabled}/>}/>

  const picker = draft && <Draft key={d.prompt?.promptId.value + '-' + d.options.length} d={d} me={me} prefs={prefs} game={game}
    view={view} changeRole={session?.changeRole} busy={busy}/>
  const layer = shop ? <BattleMarket key={shop.windowId} d={d} game={game} view={view} shop={shop}
      closePreview={preview ? close : undefined} clock={clock} hide={() => fold(shop.windowId)}/>
    : openingHand ? controls : duel && picker
  const overlay = layer && <>
    <div className="ws-overlay" hidden={folded}>{layer}</div>
    {foldable && <button className="ws-restore" hidden={!folded} onClick={openShop}>
      {playing ? '进入商店' : '返回商店'}
      {view.shopRemainingMilliseconds != null &&
        <Countdown key={shop.windowId} milliseconds={view.shopRemainingMilliseconds} running label="购买剩余时间"/>}
    </button>}
  </>
  return <main data-opening-action={!!opening && playing || undefined}
    className={'battle' + (duel ? ' ws-duel' : '') + (draft ? duel ? ' ws-drafting' : ' drafting' : '') +
    (shop && !folded ? ' ws-shopping' : '')}>
    <header className="bar game-nav">
      <div className="tools">
        {!hideExit && <button className="text-button" aria-label={session ? '离开' : '返回地图'}
          onClick={onExit ?? (finished ? onFinish : () => setPanel('exit'))}>
          <ArrowLeft/> <span>{session ? '离开' : '返回地图'}</span></button>}
        <b className="table-title">{view.room.modeName}</b>
        {session && <>
          <small className="room-number">{view.room.id}</small>
          <LinkBadge status={session.status}/>
          <DisconnectedSeats session={session} view={view}/>
        </>}
      </div>
      {!draft && !choosing && !shop && <div className="turn-info">
        <span>{finished ? '终局' : game.turnNumber > 0 ? '第 ' + game.turnNumber + ' 回合' : '开局'}</span>
        {current && <b>{seatTitle(current, view.viewerSeat, game.tableOrder)}</b>}
        {!playing && !finished && <span>{d.prompt?.kind === 'OpeningHand' ? '起手牌' : phases[game.phase]}</span>}
      </div>}
      <div className="tools">
        {tools}
        {duel && !choosing && <BattleStatus game={game} view={view} show={() => setPanel('status')}/>}
        {!draft && <>{!duel && <span className="pile" title="牌堆 / 弃牌堆"><Layers size={16}/>{table.piles?.draw ?? '—'} / {table.piles?.discard ?? '—'}</span>}
          <button className="icon journal-button" title="战报 · L" aria-label="战报" aria-keyshortcuts="L"
            aria-expanded={panel === 'journal'} onClick={() => setPanel(panel === 'journal' ? null : 'journal')}><ScrollText/></button></>}
        <button className="icon help" title="规则 · F1" aria-label="规则" aria-keyshortcuts="F1" onClick={() => setPanel('rules')}><CircleHelp/></button>
        <AudioMenu profile={profile}/><Settings profile={profile}/><Fullscreen/>
      </div>
    </header>
    {banner}
    {draft && !duel ? picker : <>
        {!duel && !choosing && <BattleStatus game={game} view={view} show={() => setPanel('status')}/>}
        <Table table={table} opponentClock={opponentClock} record={log} prefs={prefs} profile={profile} viewer={view.viewerSeat} seats={view.seats} order={game.tableOrder}
          game={game} view={view} handOrder={hand} opening={<>
            {duel && game.wushuang && !choosing && <>
              <div className="ws-pile">
                <b>{game.wushuang.roundNumber ? '第 ' + game.wushuang.roundNumber + ' 轮' :
                  game.turnNumber ? '第 ' + game.turnNumber + ' 回合' : '开局'}</b>
                <span>剩余牌 {table.piles?.draw ?? '—'}</span>
              </div>
              <button className="duel-store" title={'商店预览 · ' + game.wushuang.tokens + ' 虎符'} aria-label="商店预览" disabled={!canPreview || !!overlay}
                onClick={() => setPanel('preview')}>
                <img src="/art/Wushuang/roguelike1v1_hufu_icon.png" alt=""/>
                <b>{game.wushuang.tokens}</b>
              </button>
            </>}
            {opening}
          </>} campaign={!session} decision={d} controls={overlay ? null : controls} overlay={overlay} overlayHidden={folded}/>
      </>}
    <div className="fx-host" aria-hidden="true" ref={host}/>
    {panel === 'journal' && <Journal entries={log} game={game} viewer={view.viewerSeat} close={close}/>}
    {panel === 'rules' && <Rules {...{close,modeId:view.room.modeId,view}}/>}
    {panel === 'status' && <BattleRules game={game} view={view} close={close}/>}
    {session && panel === 'exit' && <Modal title="离开对局" close={close}>
      <p>{view.room.humans === 1 ? '离开后本局结束，无法继续。' : '离开后，AI 会接管你的座位，本局无法重新加入。'}</p>
      <p className="muted">刷新当前标签页可以恢复座位。</p>
      {session.error && <p className="problem">{session.error}</p>}
      <div className="row leave"><button className="secondary" onClick={close}>继续对局</button>
        <button className="primary grow" onClick={session.leave} disabled={session.busy}><Flag size={16}/>确认离开</button></div>
    </Modal>}
    {finished && summary && (duel
      ? <DuelResult game={game} view={view} skins={prefs.skins} close={() => setSummary(false)}
          report={() => { setSummary(false); setPanel('journal') }} leave={onFinish} error={error}/>
      : <Result game={game} view={view} close={() => setSummary(false)} leave={onFinish} error={error} campaign={!session}/>)}
    {session?.uncertain ? <div className="notice" role="alert">未收到操作回执
      <button className="secondary" disabled={session.busy} onClick={() => session.submit(session.uncertain!)}>重试原操作</button></div>
      : <ErrorNote text={error} dismiss={dismiss ?? close}/>}
    {failed && prefs.effects && <div className="fx-warning">特效加载失败，仍可正常出牌</div>}
  </main>
}
