import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Relative base so the built app works from any path (e.g. GitHub Pages /<repo>/).
export default defineConfig({
  base: './',
  plugins: [react()],
  server: { port: 5173 },
})
