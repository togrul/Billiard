import { defineConfig } from 'vite';
import laravel from 'laravel-vite-plugin';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
    plugins: [
        laravel({
            // resources/js/toasts.jsx: the Sonner toast island the admin panel loads (resources/views/filament/styles.blade.php)
            input: ['resources/css/app.css', 'resources/js/app.js', 'resources/js/toasts.jsx'],
            refresh: true,
        }),
        react(),
        tailwindcss(),
    ],
    server: {
        watch: {
            ignored: ['**/storage/framework/views/**'],
        },
    },
});
