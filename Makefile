# One entry point for humans and Claude Code.  `make help`
# the dev server's Admin API token: the one the admin panel uses (admin/.env KIY_API_TOKEN); override with ADMIN_TOKEN=...
ADMIN_TOKEN ?= $(shell sed -n 's/^KIY_API_TOKEN=//p' admin/.env 2>/dev/null)

.PHONY: help design cosmetics content content-size design-check art-check server db server-test core-test sim golden balls unity-all unity-scene unity-test shots android ios ios-sim android-release ios-release verify

help:          ## list targets
	@grep -E '^[a-z-]+:.*##' $(firstword $(MAKEFILE_LIST)) | awk -F':.*## ' '{printf "  %-14s %s\n", $$1, $$2}'

core-test:     ## Kiy.Core tests (fixed-point maths, physics, golden shots)
	dotnet test core/Kiy.Core.Tests
design:        ## design handoff → game: screens (Resources/Design), item art, tokens (needs Chrome + Pillow)
	node tools/design/convert.mjs
	python3 tools/design/trim.py
	python3 tools/design/room.py
	python3 tools/design/table3d.py
	$(MAKE) cosmetics
	node tools/design/art.mjs
	python3 tools/design/trim_art.py
	python3 tools/design/tokens.py
	python3 tools/content.py split
cosmetics:     ## cosmetics handoff → shared/config catalog + prices, item pictures, cue skins, ball sets (Chrome + Pillow)
	python3 tools/design/cosmetics_import.py
	node tools/design/cosmetics.mjs
	node tools/design/animated.mjs
	python3 tools/design/cosmetics_textures.py
	python3 tools/content.py split
content:       ## store art → the server's content folder (shared/content or KIY_CONTENT_DIR=…) + manifest.json + Resources/remote-art.txt
	python3 tools/content.py sync
content-size:  ## the art's cost: disk vs estimated ASTC in the iOS/Android build, in the app vs downloaded
	python3 tools/content.py measure

design-check:  ## draw every screen in Unity and compare with the design → logs/ui/compare/*.png
	./tools/unity.sh playmode
	python3 tools/design/compare.py
art-check:     ## draw every store item's in-game look in Unity, compare with its designer picture → logs/art/compare/*.png, logs/art/summary.md (exit 1 on a mismatch)
	./tools/unity.sh art
	python3 tools/design/art_check.py
server:        ## match server on ws://0.0.0.0:8787/ws, local database "kiy", fake store on (development only); Admin API token from admin/.env KIY_API_TOKEN
	dotnet run --project server/Kiy.Server -- --Store:AllowFake=true $(if $(ADMIN_TOKEN),--Admin:Token=$(ADMIN_TOKEN))
admin:         ## admin panel (Laravel + Filament) on http://localhost:8000/admin; talks only to the server's Admin API (admin/README.md)
	cd admin && php artisan serve --port=8000
db:            ## create the local database "kiy" (PostgreSQL 16 on localhost)
	createdb kiy 2>/dev/null || true
server-test:   ## server tests (Docker needed: each test gets a fresh PostgreSQL)
	dotnet test server/Kiy.Server.Tests
sim:           ## physics bench: break statistics and server cost per shot
	dotnet run -c Release --project tools/Kiy.Sim
golden:        ## REWRITE shared/golden/shots.txt (only after a deliberate physics change)
	dotnet run -c Release --project tools/Kiy.Sim -- --golden shared/golden/shots.txt
balls:         ## redraw the 16 ball textures (needs Pillow)
	python3 tools/gen_ball_textures.py
unity-all:     ## first-time Unity: open + setup + scene + tests
	./tools/unity.sh all
unity-scene:   ## rebuild Main.unity, materials and textures from code
	./tools/unity.sh scene
unity-test:    ## Unity EditMode tests (golden shots inside Unity)
	./tools/unity.sh test
shots:         ## render the table to logs/shots/*.png
	./tools/unity.sh shots
android:       ## development APK → builds/android/kiy.apk
	./tools/unity.sh android
ios:           ## Xcode project for a device → builds/ios
	./tools/unity.sh ios
ios-sim:       ## iPhone Simulator app (no Apple account) → builds/ios-sim-app
	KIY_IOS_SIMULATOR=1 ./tools/unity.sh ios
	cd builds/ios-sim && xcodebuild -project Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Debug -sdk iphonesimulator \
		-destination 'generic/platform=iOS Simulator' -derivedDataPath ../ios-sim-app -jobs 6 CODE_SIGNING_ALLOWED=NO -quiet build
	@ls -d builds/ios-sim-app/Build/Products/Debug-iphonesimulator/*.app
android-release: ## Google Play .aab (KIY_SERVER_URL=wss://…, KIY_VERSION, KIY_BUILD, KIY_KEYSTORE…; docs/LAUNCH.md)
	./tools/unity.sh android-release
ios-release:   ## TestFlight Xcode project → builds/ios-release (KIY_APPLE_TEAM, KIY_BUILD…; docs/LAUNCH.md)
	./tools/unity.sh ios-release
verify:        ## everything that needs no device: .NET tests and Unity tests
	dotnet test core/Kiy.Core.Tests
	dotnet test server/Kiy.Server.Tests
	./tools/unity.sh test
