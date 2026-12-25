import { lazy, Suspense, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { LoaderCircle } from 'lucide-react'
import { Lobby, WaitingRoom, LinkBadge } from './Lobby'
import { usePreferences } from './preferences'
import { useBackgroundAudio } from './localAudio'
import { useRoom } from './useRoom'
import { Battle } from './Battle'
import { Practice } from './Practice'
import { rememberMatch } from './history'
import { loadArtwork } from './art'
import { useArtworkUpdates } from './portraitSheets'
import './style.css'
import './battle.css'
import './archive.css'
import './lobby.css'

const Tutorial = lazy(() => import('./Tutorial').then(module => ({default:module.Tutorial})))
const Shanhe = lazy(() => import('./shanhe/Shanhe').then(module => ({default:module.Shanhe})))
const Studio = lazy(() => import('./custom/Studio').then(module => ({default:module.Studio})))

function App() {
  useArtworkUpdates()
  const profile = usePreferences()
  useBackgroundAudio(profile)
  const session = useRoom()
  const [route, setRoute] = useState(location.hash)
  useEffect(() => {
    const sync = () => setRoute(location.hash)
    window.addEventListener('hashchange', sync)
    return () => window.removeEventListener('hashchange', sync)
  }, [])
  const { connection, view } = session
  useEffect(() => { if (view?.summary) void rememberMatch(view.summary) }, [view?.summary])
  function close() {
    history.replaceState(null,'',location.pathname + location.search)
    setRoute('')
  }
  // A direct mode link opens setup only. A restored seat or an invitation
  // always wins, and leaving a match returns to the regular lobby.
  const duelLink = route === '#wushuang'
  const voiceLink = /^#voices\/([a-z0-9:_-]+)$/i.exec(route)?.[1]
  useEffect(() => {
    if ((duelLink || voiceLink) && (connection || new URLSearchParams(location.search).has('room'))) close()
  }, [connection,duelLink,voiceLink])
  if (!connection) return <Suspense fallback={<main className="boot"><LoaderCircle className="spin"/></main>}>
    {route === '#tutorial' ? <Tutorial {...{profile,close}}/>
      : route === '#shanhe' ? <Shanhe {...{profile,close}}/>
      : route === '#custom' ? <Studio {...{profile,close}}/>
      : route === '#practice' || route === '#practice/harvest'
        ? <Practice key={route} {...{profile,close}} harvest={route === '#practice/harvest'}/>
      : <Lobby key={duelLink ? 'duel' : voiceLink ?? 'lobby'} session={session} profile={profile} duelLink={duelLink ? close : undefined}
          voiceLink={voiceLink ? {id:voiceLink, close} : undefined}
          practice={() => { location.hash = 'practice' }}/>}
  </Suspense>
  if (!view) return <main className="waiting"><section className="connection">
    <LoaderCircle className="spin"/><h2>正在恢复房间 {connection.roomId}</h2>
    <LinkBadge status={session.status}/>
    {session.status === 'offline' && <>
      <button className="secondary" onClick={() => location.reload()}>重新连接</button>
      <button className="text-button" onClick={() => {
        if (window.confirm('清除本页的座位凭证后，将无法返回这个座位。确定放弃恢复？')) session.forget()
      }}>放弃恢复</button>
    </>}
  </section></main>
  if (view.room.phase === 'Waiting') return <WaitingRoom {...{session,profile,view}}/>
  if (view.room.phase === 'Faulted' || !view.game) return <main className="waiting"><section className="connection">
    <h2>本局已中断</h2><p>{view.messages.at(-1) ?? '房间无法继续，请重新开局。'}</p>
    {session.error && <p className="problem">{session.error}</p>}
    <button className="primary" onClick={session.leave} disabled={session.busy}>返回大厅</button>
  </section></main>
  return <Battle key={connection.roomId} {...{session,profile,view}} game={view.game}/>
}

void loadArtwork()
createRoot(document.getElementById('root')!).render(<App/>)
