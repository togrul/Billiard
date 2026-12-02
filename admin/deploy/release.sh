#!/usr/bin/env bash
# Prepares the admin panel for production in the folder it runs from (run it on the server, inside admin/, after
# pulling the code). It does not touch the game server. Safe to run again: every step is idempotent.
#   APP_ENV=production, APP_DEBUG=false and the KIY_* values must already be in .env.
set -euo pipefail
cd "$(dirname "$0")/.."

grep -q '^APP_DEBUG=false' .env || { echo "APP_DEBUG=false .env-də yoxdur: production-da debug açıq qala bilməz" >&2; exit 1; }

composer install --no-dev --optimize-autoloader --no-interaction
npm ci
npm run build                      # Sonner toasts → public/build (git-də yoxdur)
rm -f public/hot                   # a leftover dev-server pointer would load assets from Vite

php artisan migrate --force        # only the panel's own users / sessions / cache tables
php artisan optimize               # config + routes + events + views cached
php artisan filament:optimize      # Filament components + Blade icons cached

echo "Hazırdır. php-fpm-i yenidən yükləyin (OPcache köhnə kodu saxlamasın)."
