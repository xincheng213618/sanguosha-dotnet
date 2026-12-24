import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Check, Maximize, Minimize, Settings2, X } from 'lucide-react'
import type { Profile } from './preferences'

export function Modal({ title, close, children, size = '' }: {
  title: string; close: () => void; children: ReactNode; size?: string
}) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = ref.current!
    d.showModal()
    return () => d.close()
  }, [])
  return <dialog ref={ref} className={'modal ' + size} aria-label={title}
    onCancel={event => { event.preventDefault(); close() }}
    onClick={event => { if (event.target === ref.current) close() }}>
    <div className="panel">
      <header className="bar"><h2>{title}</h2><button type="button" aria-label="关闭" className="icon" onClick={close}><X /></button></header>
      <div className="modal-body">{children}</div>
    </div>
  </dialog>
}

export function Fullscreen() {
  const [full, setFull] = useState(!!document.fullscreenElement)
  useEffect(() => {
    const update = () => setFull(!!document.fullscreenElement)
    document.addEventListener('fullscreenchange', update)
    return () => document.removeEventListener('fullscreenchange', update)
  }, [])
  if (!document.fullscreenEnabled) return null
  const toggle = () => (full ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => {})
  return <button className="icon" aria-label={full ? '退出全屏' : '全屏'} title={full ? '退出全屏' : '全屏'} onClick={toggle}>
    {full ? <Minimize/> : <Maximize/>}
  </button>
}

export function Settings({ profile }: { profile: Profile }) {
  const [open, setOpen] = useState(false)
  const { prefs, update } = profile
  return <>
    <button type="button" className="icon" aria-label="设置" title="设置" onClick={() => setOpen(true)}><Settings2 /></button>
    {open && <Modal title="游戏设置" close={() => setOpen(false)}>
      <div className="setting"><span>战斗特效</span>
        <button role="switch" aria-checked={prefs.effects} aria-label="战斗特效" className="switch"
          onClick={() => update({ effects: !prefs.effects })}><span>{prefs.effects && <Check size={14}/>}</span></button>
      </div>
      <div className="setting"><span>战斗音效</span>
        <button role="switch" aria-checked={prefs.sounds} aria-label="战斗音效" className="switch"
          onClick={() => update({ sounds: !prefs.sounds })}><span>{prefs.sounds && <Check size={14}/>}</span></button>
      </div>
      <div className="setting"><span>演出速度</span><div className="segments">
        {([['从容', .7], ['标准', 1], ['快速', 2]] as const).map(([label, speed]) =>
          <button key={speed} aria-pressed={prefs.speed === speed} onClick={() => update({ speed })}>{label}</button>)}
      </div></div>
      <p className="muted">这些设置仅在本机生效，修改后会自动保存。</p>
      <button className="primary wide" onClick={() => setOpen(false)}>完成</button>
    </Modal>}
  </>
}

export function ModePicker({ profile }: { profile: Profile }) {
  const { prefs, update } = profile
  return <div className="modes">
    <div className="segments" aria-label="人数">{([8, 5] as const).map(n =>
      <button key={n} aria-pressed={n === prefs.count} onClick={() => update({ count: n })}>{n === 8 ? '八人身份' : '五人身份'}</button>)}
    </div>
    <div className="segments" aria-label="牌堆">
      <button aria-pressed={prefs.military} onClick={() => update({ military: true })} title="军争 160 张">军争</button>
      <button aria-pressed={!prefs.military} onClick={() => update({ military: false })} title="标准 108 张">标准</button>
    </div>
  </div>
}

export function ErrorNote({ text, dismiss }: { text: string; dismiss: () => void }) {
  if (!text) return null
  return <div role="alert" className="notice">{text}<button className="icon" aria-label="关闭提示" onClick={dismiss}><X size={18} /></button></div>
}
