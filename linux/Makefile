CC ?= cc
CFLAGS ?= -O2 -g -D_FORTIFY_SOURCE=2
override CFLAGS += -std=c11 -D_GNU_SOURCE -Wall -Wextra -Wshadow -Wconversion -Wno-sign-conversion -fstack-protector-strong -fPIE
LDFLAGS ?= -pie -Wl,-z,relro,-z,now
BUILD ?= build
SOURCES = packet request engine queue main
OBJECTS = $(SOURCES:%=$(BUILD)/%.o)

$(BUILD)/goodbyedpi-engine: $(OBJECTS)
	$(CC) $(CFLAGS) $(LDFLAGS) -o $@ $^
$(BUILD)/%.o: src/%.c src/packet.h src/request.h src/engine.h src/queue.h | $(BUILD)
	$(CC) $(CFLAGS) -c -o $@ $<
$(BUILD):
	mkdir -p $@
# The engine's logic with the address and undefined-behaviour checkers on, and the command.
test: | $(BUILD)
	$(CC) -std=c11 -D_GNU_SOURCE -O1 -g -Wall -Wextra -fsanitize=address,undefined -fno-sanitize-recover -o $(BUILD)/test tests/test_engine.c src/engine.c src/request.c src/packet.c
	$(BUILD)/test
	bash tests/test_gdpi.sh
# The window: a single file. One built elsewhere (ui/publish) is taken as it is; otherwise this needs the .NET 10 SDK.
ui: ui/publish/goodbyedpi-tray
ui/publish/goodbyedpi-tray:
	dotnet publish ui -c Release -r $(if $(filter aarch64,$(shell uname -m)),linux-arm64,linux-x64) -o ui/publish
install: $(BUILD)/goodbyedpi-engine ui
	install -Dm755 ui/publish/goodbyedpi-tray $(DESTDIR)/usr/bin/goodbyedpi-tray
	install -Dm755 packaging/control $(DESTDIR)/usr/lib/goodbyedpi-tray/control
	install -Dm644 packaging/io.github.trfurkan.goodbyedpi-tray.policy $(DESTDIR)/usr/share/polkit-1/actions/io.github.trfurkan.goodbyedpi-tray.policy
	install -Dm644 packaging/goodbyedpi-tray.desktop $(DESTDIR)/usr/share/applications/goodbyedpi-tray.desktop
	install -Dm644 packaging/goodbyedpi-tray.png $(DESTDIR)/usr/share/icons/hicolor/256x256/apps/goodbyedpi-tray.png
	install -Dm644 -t $(DESTDIR)/usr/lib/goodbyedpi-tray/licenses packaging/licenses/*
	install -Dm644 ../LICENSE $(DESTDIR)/usr/lib/goodbyedpi-tray/licenses/LICENSE-goodbyedpi-tray.txt
	install -Dm644 ../NOTICE $(DESTDIR)/usr/lib/goodbyedpi-tray/licenses/NOTICE-goodbyedpi-tray.txt
	install -Dm755 $(BUILD)/goodbyedpi-engine $(DESTDIR)/usr/lib/goodbyedpi-tray/goodbyedpi-engine
	install -Dm644 sites.conf $(DESTDIR)/usr/lib/goodbyedpi-tray/sites.conf
	install -Dm755 gdpi $(DESTDIR)/usr/bin/gdpi
	install -Dm644 packaging/goodbyedpi-tray.service $(DESTDIR)/usr/lib/systemd/system/goodbyedpi-tray.service
	install -Dm644 ../LICENSE $(DESTDIR)/usr/share/licenses/goodbyedpi-tray/LICENSE
	install -Dm644 ../NOTICE $(DESTDIR)/usr/share/licenses/goodbyedpi-tray/NOTICE
clean:
	rm -rf $(BUILD) ui/publish ui/bin ui/obj
.PHONY: ui clean test install
