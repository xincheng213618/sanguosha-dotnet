import { useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { LoaderCircle } from 'lucide-react'
import { Lobby, WaitingRoom, LinkBadge } from './Lobby'
import { usePreferences } from './preferences'
import { useRoom } from './useRoom'
import { Battle } from './Battle'
import { Practice } from './Practice'
import './style.css'
import './battle.css'

function App() {
  const profile = usePreferences()
  const session = useRoom()
  const [practice, setPractice] = useState(location.hash === '#practice')
  useEffect(() => {
    const sync = () => setPractice(location.hash === '#practice')
    window.addEventListener('hashchange', sync)
    return () => window.removeEventListener('hashchange', sync)
  }, [])
  const { connection, view } = session
  if (!connection) return practice
    ? <Practice profile={profile} close={() => {
      history.replaceState(null,'',location.pathname + location.search)
      setPractice(false)
    }}/>
    : <Lobby session={session} profile={profile} practice={() => { location.hash = 'practice' }}/>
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

createRoot(document.getElementById('root')!).render(<App/>)
