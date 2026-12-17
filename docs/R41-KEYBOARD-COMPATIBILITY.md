# R4.1 keyboard compatibility

Disable the standalone global Ctrl+Alt+N toggle, even when legacy configuration enables it. Existing tray/show-hide controls are retained. The shared native registration and message dispatch entry points refuse global keyboard use; the ticker disposes any prior owner and settings no longer advertise a disabled feature. No replacement chord, no keyboard hook, no installer/release change. Window-local shortcuts are unaffected. Runtime validation with Office and Windows pending.
