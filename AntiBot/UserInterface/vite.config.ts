import {defineConfig} from "vite";
import react from "@vitejs/plugin-react";
import svgr from "vite-plugin-svgr";

// https://vite.dev/config/
export default defineConfig({
    plugins: [react(), svgr()],
    server: {
        host: "127.0.0.1",
        port: 3200,
        strictPort: true,
        // A debug window asks this server for its lists and pictures, and the server forwards them to
        // the local data server the app started on port 3201: one origin in both builds.
        proxy: {
            "/data": "http://127.0.0.1:3201",
        },
    },
    build: {
        outDir: "build",
        emptyOutDir: true,
    },
});
