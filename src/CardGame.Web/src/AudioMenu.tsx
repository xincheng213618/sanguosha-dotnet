import { useEffect, useId, useRef, useState, type CSSProperties } from 'react'
import { ArrowBigDown, ArrowBigUp, FolderOpen, Music, Volume2, VolumeX } from 'lucide-react'
import { localTrack, sceneMusic, setLocalTrack } from './localAudio'
import type { Profile } from './preferences'
import './audioMenu.css'

const channels = [
  ['总音量','volume','sounds',.4],
  ['背景音乐','musicVolume','music',.28],
  ['武将配音','voiceVolume','voices',1],
  ['卡牌声音','cardVolume',null,1],
  ['其他音效','effectVolume',null,1],
] as const

function BattleTrack({prefs,update}: Profile) {
  const [local, setLocal] = useState('')
  const [original, setOriginal] = useState('')
  const [busy, wait] = useState(true)
  const [error, fail] = useState('')
  useEffect(() => {
    let live = true
    void sceneMusic().then(list => { if (live) setOriginal(list.battle ?? '') })
    void localTrack('battle').then(file => { if (live) setLocal(file?.name ?? '') })
      .catch(() => { if (live) fail('浏览器未开放本地音频存储。') })
      .finally(() => { if (live) wait(false) })
    return () => { live = false }
  }, [])
  async function choose(file: File) {
    wait(true)
    fail('')
    try {
      await setLocalTrack('battle',file)
      setLocal(file.name)
      update({battleTrack:'local'})
    } catch (cause) { fail(cause instanceof Error ? cause.message : '音频无法使用。') }
    finally { wait(false) }
  }
  const custom = !!local && prefs.battleTrack !== 'default'
  return <>
    <div className="audio-quick-track">
      <label>牌局内背景音乐
        <select value={custom ? 'local' : 'default'} disabled={busy || !local}
          title={custom ? local : original || '未配置本机曲目'}
          onChange={e => update({battleTrack:e.target.value === 'default' ? 'default' : 'local'})}>
          <option value="default">{busy ? '读取中…' : original ? '默认' : '无默认曲目'}</option>
          {local && <option value="local">{local}</option>}
        </select>
      </label>
      <label className="audio-quick-file" title="选择本地对局音乐">
        <FolderOpen size={18}/>
        <input type="file" aria-label="选择本地对局音乐" accept="audio/*" disabled={busy}
          onChange={e => {
            const file = e.target.files?.[0]
            e.target.value = ''
            if (file) void choose(file)
          }}/>
      </label>
    </div>
    {error && <small role="alert">{error}</small>}
  </>
}

export function AudioMenu({profile}: {profile:Profile}) {
  const {prefs,update} = profile
  const id = useId()
  const button = useRef<HTMLButtonElement>(null)
  const popover = useRef<HTMLDivElement>(null)
  const [open, show] = useState(false)
  const [expanded, expand] = useState(false)
  const previous = useRef({cardVolume:1,effectVolume:1})
  const muted = !prefs.sounds || prefs.volume === 0
  function place() {
    const {bottom,right} = button.current!.getBoundingClientRect()
    const style = popover.current!.style
    style.setProperty('--audio-top',Math.min(bottom + 7,innerHeight / 3) + 'px')
    style.setProperty('--audio-right', Math.max(6,innerWidth - right - 62) + 'px')
  }
  useEffect(() => {
    if (!open) return
    window.addEventListener('resize',place)
    return () => window.removeEventListener('resize',place)
  }, [open])
  return <>
    <button className="icon audio-quick-trigger" type="button" ref={button} popoverTarget={id}
      onKeyDown={e => {
        // Escape can arrive on the trigger before the deferred toggle event.
        if (e.key === 'Escape' && popover.current?.matches(':popover-open')) e.stopPropagation()
      }}
      aria-label="快捷音量" title="快捷音量 · Ctrl + M 静音" aria-expanded={open} data-muted={muted || undefined}>
      <Music/>
    </button>
    <div popover="auto" id={id} ref={popover} role="group" aria-label="快捷音量" className="audio-quick" tabIndex={-1}
      onBeforeToggle={e => { if (e.newState === 'open') place() }}
      onToggle={e => {
        show(e.newState === 'open')
        if (e.newState === 'closed') expand(false)
        else e.currentTarget.focus({preventScroll:true})
      }}
      onKeyDown={e => { if (!e.ctrlKey || e.key.toLowerCase() !== 'm') e.stopPropagation() }}>
      {channels.slice(0,expanded ? channels.length : 2).map(([label,key,flag,fallback]) => {
        const percent = Math.round(prefs[key]*100)
        const active = (!flag || prefs[flag]) && prefs[key] > 0
        function toggle() {
          if (flag) return update({[flag]:!active,[key]:prefs[key] || fallback})
          if (key !== 'cardVolume' && key !== 'effectVolume') return
          if (active) previous.current[key] = prefs[key]
          update({[key]:active ? 0 : previous.current[key]})
        }
        return <div className="audio-quick-row" key={key}>
          <label htmlFor={id+key}>{label}</label>
          <button type="button" role="switch" aria-checked={active} aria-label={label} onClick={toggle}
            title={(active ? '关闭' : '开启') + label}>{active ? <Volume2/> : <VolumeX/>}</button>
          <input type="range" id={id+key} min={0} max={100} step={1} aria-valuetext={percent+'%'} title={percent+'%'}
            style={{'--filled':percent+'%'} as CSSProperties}
            value={percent} onChange={e => update({[key]:Number(e.target.value)/100})}/>
        </div>
      })}
      {expanded && <label className="audio-quick-check">
        <input type="checkbox" checked={prefs.avoidVoiceOverlap}
          onChange={e => update({avoidVoiceOverlap:e.target.checked})}/>
        同一武将的技能配音不重叠
      </label>}
      {open && <BattleTrack {...profile}/>}
      {profile.unsaved && <small role="status">本次音量设置未能保存。</small>}
      <button type="button" aria-expanded={expanded} className="audio-quick-more" onClick={() => expand(!expanded)}>
        {expanded ? <>收起<ArrowBigUp/></> : <>更多设置<ArrowBigDown/></>}
      </button>
    </div>
  </>
}
