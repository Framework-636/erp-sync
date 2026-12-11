import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // 5173 is Vite's usual port. strictPort = fail loudly instead of quietly
    // picking another port if something else already has it.
    port: 5173,
    strictPort: true,
    // While developing, any request the page makes to /api is passed on to the
    // ASP.NET Core API. To the browser it all looks like one site, so no CORS setup is needed.
    proxy: {
      "/api": "http://localhost:5147",
    },
  },
});
