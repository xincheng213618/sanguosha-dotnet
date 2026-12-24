import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { readdirSync } from 'node:fs'

const cardFiles = readdirSync(new URL('../CardGame.Wpf/Assets/Cards/', import.meta.url))
  .filter(path => path.endsWith('.png')).map(path => path.slice(0, -4))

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
  define: { __CARD_IMAGES__: JSON.stringify(cardFiles) },
  server: {
    proxy: {
      '/api': { target, ws: true, changeOrigin: false },
      '/health': target,
      '/art': target,
    },
  },
})
