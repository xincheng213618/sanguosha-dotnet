import { useCallback, useEffect, useRef, useState } from 'react'
import { Check, LoaderCircle, Square, Volume2 } from 'lucide-react'
import { Modal } from './Controls'
import type { Preferences, Profile, VoiceSelection } from './preferences'
import { selectedLines, voiceGroup, voiceUrl, type Voice } from './voices'

/** Auditions are requested by the user even if background battle sounds are off. */
export function useAudition(prefs: Preferences) {
  const [playing, setPlaying] = useState<Voice>()
  const [error, setError] = useState('')
  const audio = useRef<HTMLAudioElement | null>(null)
  const stop = useCallback(() => {
    audio.current?.pause()
    audio.current = null
    setPlaying(undefined)
    setError('')
  }, [])
  useEffect(() => {
    const hide = () => { if (document.hidden) stop() }
    document.addEventListener('visibilitychange', hide)
    return () => {
      document.removeEventListener('visibilitychange', hide)
      audio.current?.pause()
      audio.current = null
    }
  }, [stop])
  useEffect(() => {
    if (!audio.current) return
    const volume = prefs.volume * prefs.voiceVolume
    if (volume === 0) stop()
    else audio.current.volume = volume
  }, [prefs.volume,prefs.voiceVolume,stop])
  function toggle(voice: Voice) {
    stop()
    if (playing?.id === voice.id) return
    const volume = prefs.volume * prefs.voiceVolume
    if (volume === 0) {
      setError('请先调高总音量和武将配音音量')
      return
    }
    const sample = audio.current = new Audio(voiceUrl(voice))
    sample.volume = volume
    const failed = () => {
      if (audio.current !== sample) return
      stop()
      setError('未能播放这句台词，请重试')
    }
    sample.onended = () => { if (audio.current === sample) stop() }
    sample.onerror = failed
    setPlaying(voice)
    void sample.play().catch(failed)
  }
  return { playing, error, toggle, stop }
}

export function VoiceBook({ general, skin, voices, profile, close }: {
  general: string
  skin?: string
  voices: Voice[] | null
  profile: Profile
  close: () => void
}) {
  const { prefs, update } = profile
  const { playing, error, toggle, stop } = useAudition(prefs)
  const [draft, edit] = useState<VoiceSelection>(() => prefs.voiceSelections[general] ?? { groups: {}, preferSkin: false })
  const [tab, select] = useState('')
  const groups = new Map<string, Voice[]>()
  for (const voice of voices ?? []) {
    const name = voiceGroup(voice)
    const lines = groups.get(name) ?? []
    if (!lines.some(v => v.id === voice.id)) lines.push(voice)
    groups.set(name, lines)
  }
  const keys = [...groups.keys()].sort((a,b) => Number(a === 'death') - Number(b === 'death'))
  const active = tab || keys[0]
  const lines = (groups.get(active) ?? []).sort((a,b) => Number(b.skinId === skin) - Number(a.skinId === skin))
  const chosen = new Set(draft.groups[active] ?? selectedLines(lines, skin).map(v => v.id))
  const override = draft.groups[active] !== undefined
  const enabled = selectedLines(lines, skin, draft)
  function change(voice: Voice) {
    if (chosen.has(voice.id)) chosen.delete(voice.id)
    else chosen.add(voice.id)
    edit({ ...draft, groups: { ...draft.groups, [active]: [...chosen] } })
  }
  function followSkin() {
    const groups = { ...draft.groups }
    delete groups[active]
    edit({ ...draft, groups })
  }
  function save() {
    const voiceSelections = { ...prefs.voiceSelections }
    if (draft.preferSkin || Object.keys(draft.groups).length) voiceSelections[general] = draft
    else delete voiceSelections[general]
    update({ voiceSelections })
    close()
  }

  return <Modal title="武将台词" size="archive-dialog voice-book" close={close} quickSettings={profile}>
    {!voices ? <div role="status" className="empty"><LoaderCircle className="spin"/>正在载入台词</div>
      : !voices.length ? <p className="empty">暂未收录这位武将的配音。</p> : <>
        <nav className="archive-tabs" aria-label="台词分类">
          {keys.map(key => <button key={key} aria-pressed={active === key}
            onClick={() => { stop(); select(key) }}>{groups.get(key)![0].skillName}</button>)}
        </nav>
        <div className="voice-list" key={active}>
          {lines.map((v,i) => {
            const current = !!skin && v.skinId === skin
            const title = v.skinName.split('*')[0]
            const text = v.lineText || v.skillName + ' · ' + (i + 1)
            const isPlaying = playing?.id === v.id
            return <div className="voice-row" key={v.id} data-playing={isPlaying}>
              <button className="voice-select" role="checkbox" aria-checked={chosen.has(v.id)}
                aria-label={title + ' · ' + text} onClick={() => change(v)}>
                <span className="archive-check">{chosen.has(v.id) && <Check size={17} />}</span>
                {current && <small>当前皮肤</small>}
                <span><b>【{title}】</b>{text}</span>
              </button>
              <button className="voice-item" aria-label={(isPlaying ? '停止试听' : '试听') + ' · ' + text}
                onClick={() => toggle(v)}>
                {isPlaying ? <Square fill="currentColor" /> : <Volume2 />}
              </button>
            </div>
          })}
        </div>
        <div className="voice-status" role="status">
          {error || (enabled.length === 0
            ? override ? '已停用这类台词' : '当前皮肤没有对应台词，可手动勾选'
            : '已选 ' + chosen.size + ' / ' + lines.length + (enabled.length < chosen.size ? ' · 优先播放 ' + enabled.length + ' 句' : ''))}
        </div>
        <footer className="voice-footer">
          <button className="archive-link" disabled={!override} onClick={followSkin}>恢复默认</button>
          <button className="archive-red" onClick={save}>保存</button>
          <button role="checkbox" aria-checked={draft.preferSkin}
            title="已选台词中有当前皮肤的录音时，只播放这些录音"
            onClick={() => edit({ ...draft, preferSkin: !draft.preferSkin })}>
            <span className="archive-check">{draft.preferSkin && <Check size={17}/>}</span>当前皮肤台词优先
          </button>
        </footer>
      </>}
  </Modal>
}
