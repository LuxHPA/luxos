# Builds lux-console. Needs a C compiler, FreeType and zlib.
CC ?= cc
CFLAGS ?= -O2 -g
CFLAGS += -std=gnu11 -Wall -Wextra -D_GNU_SOURCE $(shell pkg-config --cflags freetype2)
LDLIBS += $(shell pkg-config --libs freetype2) -lz -lm

SOURCES = src/main.c src/display.c src/views.c src/brand.c src/canvas.c src/text.c src/system.c src/probe.c

lux-console: $(SOURCES) $(wildcard src/*.h)
	$(CC) $(CFLAGS) $(LDFLAGS) -o $@ $(SOURCES) $(LDLIBS)

clean:
	rm -f lux-console

.PHONY: clean
