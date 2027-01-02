import { defineConfig } from 'astro/config';
import cloudflare from '@astrojs/cloudflare';

export default defineConfig({
  site: 'https://clearlock.farhanbinamin.com',
  devToolbar: { enabled: false },

  // The logo files live in the repo's icons/ folder, one level above the site
  vite: { server: { fs: { allow: ['..'] } } },
  // One static page: pictures are made at build time and nothing is stored,
  // so Cloudflare doesn't have to add its image service or a KV database
  adapter: cloudflare({ imageService: 'compile' }),
  session: false,
});
