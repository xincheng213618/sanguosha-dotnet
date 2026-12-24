import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { readFileSync } from 'node:fs'

type Skin = { id: string, name: string, localPath: string }
type Portrait = { key: string, skins: Skin[] }
const catalog = JSON.parse(readFileSync(new URL('../../docs/content/general-art-catalog.json', import.meta.url), 'utf8'))
const skins = Object.fromEntries(catalog.entries.map(({ key, skins }: Portrait) => [
  key, skins.map(({ id, name, localPath }) => ({ id, name, url: localPath.replace('src/CardGame.Wpf/Assets/', '/art/') })),
]))

const target = process.env.CARD_SERVER || 'http://127.0.0.1:5088'
export default defineConfig({
  plugins: [react()],
  build: {
    rollupOptions: {
      // Supplied at runtime by the same .NET host in both Vite and built clients.
      external: /^\/art\//,
      output: {
        manualChunks(id) {
          if (id.includes('/node_modules/gsap/')) return 'animation'
        },
      },
    },
  },
  define: { __PORTRAITS__: JSON.stringify(skins) },
  server: {
    proxy: {
      '/api': { target, ws: true, changeOrigin: false },
      '/health': target,
      '/art': target,
    },
  },
})
