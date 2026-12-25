import { defineConfig } from 'astro/config';

export default defineConfig({
  site: 'https://clearlock.farhanbinamin.com',
  devToolbar: { enabled: false },
  // The logo files live in the repo's icons/ folder, one level above the site
  vite: { server: { fs: { allow: ['..'] } } },
});
