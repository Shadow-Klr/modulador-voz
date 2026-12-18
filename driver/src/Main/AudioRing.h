/*
    AudioRing.h

    Bufer circular que une el altavoz virtual con el microfono virtual.

    No depende del kernel ni usa bloqueos, para poder probarlo en modo usuario
    (driver/tests). En el driver, Loopback.cpp lo protege con un spin lock.

    Es un tipo sin constructor a proposito: el kernel no ejecuta constructores
    de objetos globales. Una instancia puesta a cero es valida.
*/

#pragma once

#include <string.h>

// Formato unico de los dos extremos: 48 kHz, 16 bits, estereo.
#define RING_BYTES_PER_MS       192u
#define RING_CAPACITY           (500u * RING_BYTES_PER_MS)
#define RING_MARGIN             (10u * RING_BYTES_PER_MS)
#define RING_MAX_CHUNK          (50u * RING_BYTES_PER_MS)

struct AudioRing
{
    unsigned char   data[RING_CAPACITY];
    unsigned int    readPos;
    unsigned int    fill;       // bytes pendientes de leer
    unsigned int    maxChunk;   // mayor bloque visto, limitado a RING_MAX_CHUNK
    bool            primed;     // hay colchon suficiente para empezar a leer

    void Reset()
    {
        readPos = 0;
        fill = 0;
        maxChunk = 0;
        primed = false;
    }

    // Colchon que se acumula antes de empezar a entregar audio.
    unsigned int PrimeLevel() const { return maxChunk + RING_MARGIN; }

    // Por encima de este nivel se descarta lo mas antiguo, para que la latencia
    // no crezca si nadie lee el microfono o los relojes se desvian.
    unsigned int HighLevel() const { return 2 * maxChunk + 4 * RING_MARGIN; }

    // src == nullptr escribe silencio.
    void Write(const unsigned char* src, unsigned int bytes)
    {
        NoteChunk(bytes);

        if (bytes > RING_CAPACITY)
        {
            if (src)
            {
                src += bytes - RING_CAPACITY;
            }
            bytes = RING_CAPACITY;
        }

        if (fill + bytes > RING_CAPACITY)
        {
            Drop(fill + bytes - RING_CAPACITY);
        }

        unsigned int writePos = (readPos + fill) % RING_CAPACITY;
        unsigned int first = Min(bytes, RING_CAPACITY - writePos);
        if (src)
        {
            memcpy(data + writePos, src, first);
            memcpy(data, src + first, bytes - first);
        }
        else
        {
            memset(data + writePos, 0, first);
            memset(data, 0, bytes - first);
        }
        fill += bytes;

        if (fill > HighLevel())
        {
            Drop(fill - PrimeLevel());
        }
    }

    // Rellena siempre dst por completo; lo que falte es silencio.
    void Read(unsigned char* dst, unsigned int bytes)
    {
        NoteChunk(bytes);

        if (!primed && fill >= PrimeLevel())
        {
            primed = true;
        }

        unsigned int available = primed ? Min(bytes, fill) : 0;
        unsigned int first = Min(available, RING_CAPACITY - readPos);
        memcpy(dst, data + readPos, first);
        memcpy(dst + first, data, available - first);
        memset(dst + available, 0, bytes - available);
        Drop(available);

        if (available < bytes)
        {
            primed = false;
        }
    }

private:
    static unsigned int Min(unsigned int a, unsigned int b) { return a < b ? a : b; }

    void NoteChunk(unsigned int bytes)
    {
        bytes = Min(bytes, RING_MAX_CHUNK);
        if (bytes > maxChunk)
        {
            maxChunk = bytes;
        }
    }

    void Drop(unsigned int bytes)
    {
        readPos = (readPos + bytes) % RING_CAPACITY;
        fill -= bytes;
    }
};
