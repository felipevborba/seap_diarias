import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { fileURLToPath } from 'node:url';

// Telas e componentes comuns aos sistemas da SEAP (Diárias, PJES): src/Seap.Web.
const comum = fileURLToPath(new URL('../../Seap.Web', import.meta.url));

// Em dev, o Vite (5174) repassa /api para o backend (dotnet run, porta 5245).
// No publish, o build vai para wwwroot e o próprio Kestrel serve a SPA (porta 4445).
export default defineConfig({
  plugins: [react()],
  // A pasta comum não tem node_modules: React e o router vêm sempre daqui.
  resolve: { alias: { '@seap': comum }, dedupe: ['react', 'react-dom', 'react-router-dom'] },
  server: {
    port: 5174,
    fs: { allow: ['.', comum] },
    proxy: { '/api': 'http://localhost:5245' },
  },
  build: { outDir: 'dist', sourcemap: false },
});
