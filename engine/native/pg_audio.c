// Звук: miniaudio и наши группы с эффектами. Вызовы описаны в engine/src/PG.Audio/Native.cs, порядок полей обязан совпадать.
// Звук считается в своём потоке. Игра зовёт эти функции из одного потока и только меняет числа.
#define STB_VORBIS_HEADER_ONLY
#include "miniaudio/stb_vorbis.c"
#define MA_NO_ENCODING
#define MA_NO_GENERATION
#define MINIAUDIO_IMPLEMENTATION
#include "miniaudio/miniaudio.h"
#undef STB_VORBIS_HEADER_ONLY
#include "miniaudio/stb_vorbis.c"
#include <math.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#define PG_API __declspec(dllexport)
#include <windows.h>
#else
#define PG_API __attribute__((visibility("default")))
#endif

#define RATE 48000
#define MAX_BUSES 64
#define MAX_VOICES 512
#define ECHO_FRAMES (RATE * 2)
#define CHORUS_FRAMES 4096
#define TAU 6.28318530718f

// --- числа, которые меняет игра, а читает поток звука -----------------------------------------------
typedef struct { _Atomic unsigned bits; } Number;
static void put(Number* n, float v) { unsigned b; memcpy(&b, &v, 4); n->bits = b; }
static float get(Number* n) { unsigned b = n->bits; float v; memcpy(&v, &b, 4); return v; }

// --- фильтр второго порядка --------------------------------------------------------------------------
typedef struct { float hz, b0, b1, b2, a1, a2, z[2][2]; } Filter;

static void filter_tune(Filter* f, float hz, int high)
{
    if (hz == f->hz) return;
    f->hz = hz;
    if (hz < 10) hz = 10;
    if (hz > RATE * .45f) hz = RATE * .45f;
    float w = TAU * hz / RATE, c = cosf(w), alpha = sinf(w) / 1.41421356f, a0 = 1 + alpha;
    f->b1 = (high ? -(1 + c) : 1 - c) / a0;
    f->b0 = f->b2 = (high ? 1 + c : 1 - c) / 2 / a0;
    f->a1 = -2 * c / a0;
    f->a2 = (1 - alpha) / a0;
}

static inline float filter_run(Filter* f, int c, float x)
{
    float y = f->b0 * x + f->z[c][0];
    f->z[c][0] = f->b1 * x - f->a1 * y + f->z[c][1] + 1e-20f;
    f->z[c][1] = f->b2 * x - f->a2 * y;
    return y;
}

// --- отзвук комнаты: Freeverb (Jezar at Dreampoint, общественное достояние) ------------------------------
#define COMBS 8
#define PASSES 4
static const int comb_size[COMBS] = { 1215, 1293, 1390, 1476, 1548, 1623, 1695, 1760 };
static const int pass_size[PASSES] = { 605, 480, 371, 245 };
#define SPREAD 25
typedef struct { float comb[2][COMBS][1800], low[2][COMBS], pass[2][PASSES][640]; int at[2][COMBS], pt[2][PASSES]; } Reverb;

static float reverb_run(Reverb* r, int c, float x, float back, float damp)
{
    float out = 0;
    for (int i = 0; i < COMBS; i++)
    {
        int size = comb_size[i] + c * SPREAD;
        float y = r->comb[c][i][r->at[c][i]];
        r->low[c][i] = y * (1 - damp) + r->low[c][i] * damp + 1e-20f;
        r->comb[c][i][r->at[c][i]] = x + r->low[c][i] * back;
        if (++r->at[c][i] >= size) r->at[c][i] = 0;
        out += y;
    }
    for (int i = 0; i < PASSES; i++)
    {
        int size = pass_size[i] + c * SPREAD;
        float y = r->pass[c][i][r->pt[c][i]];
        r->pass[c][i][r->pt[c][i]] = out + y * .5f;
        if (++r->pt[c][i] >= size) r->pt[c][i] = 0;
        out = y - out;
    }
    return out;
}

// --- группа ------------------------------------------------------------------------------------------------
typedef struct { float volume, lowpass, highpass, echo, echo_time, chorus, reverb, size, damp; } BusDesc;

typedef struct
{
    ma_node_base node;                  // обязано быть первым
    Number volume, lowpass, highpass, echo, echo_time, chorus, reverb, size, damp, peak;
    float loud;                         // громкость сейчас: догоняет нужную без щелчков
    float wet_echo, wet_chorus, wet_reverb;
    Filter low, high;
    float *echo_line, *chorus_line;
    int echo_at, chorus_at;
    float phase;
    Reverb* room;
} Bus;

static ma_engine engine;
static ma_context context;
static int opened, silent_mode;
static Bus* buses[MAX_BUSES];
static int bus_count;

// эффекты выключены — группа не тратит ничего; памяти под хвосты тоже нет, пока не попросят
static void bus_process(ma_node* self, const float** in, ma_uint32* in_frames, float** out, ma_uint32* out_frames)
{
    Bus* b = (Bus*)self;
    ma_uint32 n = *out_frames;
    const float* from = in ? in[0] : NULL;
    float* to = out[0];
    float want = get(&b->volume), low = get(&b->lowpass), high = get(&b->highpass), step = 1.f / (RATE * .02f), top = 0;
    float echo = b->echo_line ? get(&b->echo) : 0, chorus = b->chorus_line ? get(&b->chorus) : 0, reverb = b->room ? get(&b->reverb) : 0;
    float back = .7f + .28f * get(&b->size), damp = .05f + .5f * get(&b->damp);
    int lag = (int)(get(&b->echo_time) * RATE);
    if (lag < 480) lag = 480;
    if (lag >= ECHO_FRAMES) lag = ECHO_FRAMES - 1;
    if (low > 0) filter_tune(&b->low, low, 0);
    if (high > 0) filter_tune(&b->high, high, 1);
    for (ma_uint32 i = 0; i < n; i++)
    {
        float s[2] = { from ? from[i * 2] : 0, from ? from[i * 2 + 1] : 0 };
        b->loud += (want - b->loud) * step * 4;
        b->wet_echo += (echo - b->wet_echo) * step;
        b->wet_chorus += (chorus - b->wet_chorus) * step;
        b->wet_reverb += (reverb - b->wet_reverb) * step;
        if (high > 0) for (int c = 0; c < 2; c++) s[c] = filter_run(&b->high, c, s[c]);
        if (low > 0) for (int c = 0; c < 2; c++) s[c] = filter_run(&b->low, c, s[c]);
        if (b->chorus_line && b->wet_chorus > 1e-4f)
        {
            b->phase += TAU * .8f / RATE;
            if (b->phase > TAU) b->phase -= TAU;
            for (int c = 0; c < 2; c++)
            {
                b->chorus_line[b->chorus_at * 2 + c] = s[c];
                float d = RATE * (.018f + .006f * sinf(b->phase + c * 1.57f)), w = floorf(d);
                int a = (b->chorus_at - (int)w + CHORUS_FRAMES) % CHORUS_FRAMES, e = (a - 1 + CHORUS_FRAMES) % CHORUS_FRAMES;
                s[c] += (b->chorus_line[a * 2 + c] * (1 - d + w) + b->chorus_line[e * 2 + c] * (d - w)) * b->wet_chorus * .7f;
            }
            b->chorus_at = (b->chorus_at + 1) % CHORUS_FRAMES;
        }
        if (b->echo_line)
        {
            int a = (b->echo_at - lag + ECHO_FRAMES) % ECHO_FRAMES;
            for (int c = 0; c < 2; c++)
            {
                float y = b->echo_line[a * 2 + c];
                b->echo_line[b->echo_at * 2 + c] = s[c] + y * .45f;
                s[c] += y * b->wet_echo;
            }
            b->echo_at = (b->echo_at + 1) % ECHO_FRAMES;
        }
        if (b->room && (b->wet_reverb > 1e-4f || reverb > 0))
        {
            float x = (s[0] + s[1]) * .015f, l = reverb_run(b->room, 0, x, back, damp), r = reverb_run(b->room, 1, x, back, damp);
            s[0] += l * b->wet_reverb * 2.5f;
            s[1] += r * b->wet_reverb * 2.5f;
        }
        for (int c = 0; c < 2; c++)
        {
            s[c] *= b->loud;
            if (fabsf(s[c]) > top) top = fabsf(s[c]);
            // громче предела не трещит, а мягко упирается; тише — не меняется
            if (b == buses[0] && fabsf(s[c]) > .9f) s[c] = copysignf(.9f + .1f * tanhf((fabsf(s[c]) - .9f) * 10), s[c]);
            to[i * 2 + c] = s[c];
        }
    }
    if (top > get(&b->peak)) put(&b->peak, top);
    (void)in_frames;
}

static ma_node_vtable bus_table = { bus_process, NULL, 1, 1, MA_NODE_FLAG_CONTINUOUS_PROCESSING | MA_NODE_FLAG_ALLOW_NULL_INPUT };

PG_API int pg_bus_add(int parent)
{
    if (!opened || bus_count >= MAX_BUSES) return -1;
    Bus* b = calloc(1, sizeof(Bus));
    ma_uint32 channels = 2;
    ma_node_config config = ma_node_config_init();
    config.vtable = &bus_table;
    config.pInputChannels = &channels;
    config.pOutputChannels = &channels;
    if (!b || ma_node_init(ma_engine_get_node_graph(&engine), &config, NULL, &b->node) != MA_SUCCESS)
    {
        free(b);
        return -1;
    }
    put(&b->volume, 1);
    b->loud = 1;
    buses[bus_count] = b;
    ma_node* to = parent >= 0 && parent < bus_count ? (ma_node*)buses[parent] : ma_engine_get_endpoint(&engine);
    ma_node_attach_output_bus(&b->node, 0, to, 0);
    return bus_count++;
}

PG_API void pg_bus_set(int bus, const BusDesc* d)
{
    if (bus < 0 || bus >= bus_count) return;
    Bus* b = buses[bus];
    // память под эффект появляется один раз и живёт до конца: поток звука мог уже заглянуть в неё
    if (d->echo > 0 && !b->echo_line) b->echo_line = calloc(ECHO_FRAMES * 2, sizeof(float));
    if (d->chorus > 0 && !b->chorus_line) b->chorus_line = calloc(CHORUS_FRAMES * 2, sizeof(float));
    if (d->reverb > 0 && !b->room) b->room = calloc(1, sizeof(Reverb));
    put(&b->volume, d->volume);
    put(&b->lowpass, d->lowpass);
    put(&b->highpass, d->highpass);
    put(&b->echo, d->echo);
    put(&b->echo_time, d->echo_time);
    put(&b->chorus, d->chorus);
    put(&b->reverb, d->reverb);
    put(&b->size, d->size);
    put(&b->damp, d->damp);
}

// самый громкий миг с прошлого вопроса
PG_API float pg_bus_peak(int bus)
{
    if (bus < 0 || bus >= bus_count) return 0;
    float v = get(&buses[bus]->peak);
    put(&buses[bus]->peak, 0);
    return v;
}

// --- голос: один играющий звук -------------------------------------------------------------------------------
// обработка голоса: громкость в каждом ухе и приглушение за стеной. Всё меняется плавно, без щелчков и рывков
typedef struct { ma_node_base node; Number open, left, right, mono; float now, gain[2], joined, z[2]; int fresh; } Tone;
typedef struct { ma_sound sound; Tone tone; } Voice;
typedef struct { float left, right, mono, pitch, open; int loop; } VoiceDesc;

static Voice* voices[MAX_VOICES];

static void tone_process(ma_node* self, const float** in, ma_uint32* in_frames, float** out, ma_uint32* out_frames)
{
    Tone* t = (Tone*)self;
    float open = get(&t->open), gain[2] = { get(&t->left), get(&t->right) }, mono = get(&t->mono);
    if (t->fresh)
    {
        t->now = open;
        t->joined = mono;
        t->gain[0] = gain[0];
        t->gain[1] = gain[1];
        t->fresh = 0;
    }
    for (ma_uint32 i = 0; i < *out_frames; i++)
    {
        t->now += (open - t->now) * .0005f;
        t->joined += (mono - t->joined) * .0007f;
        // 1 — всё слышно; к нулю остаётся только глухой низ
        float k = t->now >= .999f ? 1 : .03f + .97f * t->now * t->now * t->now, middle = (in[0][i * 2] + in[0][i * 2 + 1]) / 2;
        for (int c = 0; c < 2; c++)
        {
            t->gain[c] += (gain[c] - t->gain[c]) * .0007f;
            float x = in[0][i * 2 + c];
            x += (middle - x) * t->joined;
            t->z[c] += (x - t->z[c]) * k;
            out[0][i * 2 + c] = t->z[c] * t->gain[c];
        }
    }
    (void)in_frames;
}

static ma_node_vtable tone_table = { tone_process, NULL, 1, 1, 0 };

static ma_result sound_from_file(const char* path, ma_uint32 flags, int memory, ma_node* to, ma_sound* sound)
{
    ma_sound_config c = ma_sound_config_init_2(&engine);
    c.flags = flags;
    c.pInitialAttachment = to;
#ifdef _WIN32
    wchar_t wide[4096];
    if (!MultiByteToWideChar(CP_UTF8, 0, path, -1, wide, 4096)) return MA_INVALID_ARGS;
    if (memory) c.pFilePath = path;
    else c.pFilePathW = wide;
#else
    c.pFilePath = path;
#endif
    return ma_sound_init_ex(&engine, &c, sound);
}

// Звуки собранной игры лежат в зашифрованном пакете: сюда они приходят уже расшифрованными. Имя — какое угодно.
PG_API int pg_sound_memory(const char* name, const void* data, int size)
{
    if (!opened || size <= 0) return 0;
    void* copy = malloc(size);      // живёт, пока живёт движок звука
    if (!copy) return 0;
    memcpy(copy, data, size);
    ma_result made = ma_resource_manager_register_encoded_data(ma_engine_get_resource_manager(&engine), name, copy, size);
    if (made != MA_SUCCESS) free(copy);
    return made == MA_SUCCESS || made == MA_ALREADY_EXISTS;
}

// stream: 0 — прочитать целиком, 1 — с диска по ходу, 2 — из памяти (pg_sound_memory)
PG_API int pg_voice_add(const char* path, int bus, int stream)
{
    if (!opened || bus < 0 || bus >= bus_count) return -1;
    int n = 0;
    while (n < MAX_VOICES && voices[n]) n++;
    if (n == MAX_VOICES) return -1;
    Voice* v = calloc(1, sizeof(Voice));
    ma_uint32 channels = 2;
    ma_node_config config = ma_node_config_init();
    config.vtable = &tone_table;
    config.pInputChannels = &channels;
    config.pOutputChannels = &channels;
    if (!v || ma_node_init(ma_engine_get_node_graph(&engine), &config, NULL, &v->tone.node) != MA_SUCCESS)
    {
        free(v);
        return -1;
    }
    put(&v->tone.open, 1);
    v->tone.fresh = 1;
    // стороны и дальность считаем сами: у miniaudio они слишком резкие
    ma_uint32 flags = (stream == 1 ? MA_SOUND_FLAG_STREAM : stream == 0 ? MA_SOUND_FLAG_DECODE : 0) | MA_SOUND_FLAG_NO_SPATIALIZATION;
    if (sound_from_file(path, flags, stream == 2, (ma_node*)&v->tone, &v->sound) != MA_SUCCESS)
    {
        ma_node_uninit(&v->tone.node, NULL);
        free(v);
        return -1;
    }
    ma_node_attach_output_bus(&v->tone.node, 0, buses[bus], 0);
    voices[n] = v;
    return n;
}

static Voice* voice_at(int n) { return n >= 0 && n < MAX_VOICES ? voices[n] : NULL; }

PG_API void pg_voice_remove(int n)
{
    Voice* v = voice_at(n);
    if (!v) return;
    ma_sound_uninit(&v->sound);
    ma_node_uninit(&v->tone.node, NULL);
    free(v);
    voices[n] = NULL;
}

PG_API void pg_voice_set(int n, const VoiceDesc* d)
{
    Voice* v = voice_at(n);
    if (!v) return;
    ma_sound_set_pitch(&v->sound, d->pitch > .01f ? d->pitch : .01f);
    ma_sound_set_looping(&v->sound, d->loop != 0);
    put(&v->tone.left, d->left);
    put(&v->tone.right, d->right);
    put(&v->tone.mono, d->mono);
    put(&v->tone.open, d->open);
}

PG_API void pg_voice_play(int n, int on)
{
    Voice* v = voice_at(n);
    if (!v) return;
    if (on) ma_sound_start(&v->sound);
    else ma_sound_stop(&v->sound);
}

PG_API void pg_voice_seek(int n, float seconds)
{
    Voice* v = voice_at(n);
    ma_uint32 rate = 0;
    if (v && ma_sound_get_data_format(&v->sound, NULL, NULL, &rate, NULL, 0) == MA_SUCCESS) ma_sound_seek_to_pcm_frame(&v->sound, (ma_uint64)(seconds * rate));
}

// петля: вступление звучит один раз, дальше — по кругу от start до end. Секунды; end 0 — до конца файла
PG_API void pg_voice_loop(int n, float start, float end)
{
    Voice* v = voice_at(n);
    ma_uint32 rate = 0;
    if (!v || ma_sound_get_data_format(&v->sound, NULL, NULL, &rate, NULL, 0) != MA_SUCCESS) return;
    ma_data_source* from = ma_sound_get_data_source(&v->sound);
    ma_uint64 first = (ma_uint64)(start * rate), last = end > start ? (ma_uint64)(end * rate) : ~(ma_uint64)0;
    ma_data_source_set_loop_point_in_pcm_frames(from, first, last);
}

// 0 — стоит, 1 — играет, 2 — доиграл
PG_API int pg_voice_state(int n)
{
    Voice* v = voice_at(n);
    if (!v) return 2;
    return ma_sound_at_end(&v->sound) ? 2 : ma_sound_is_playing(&v->sound) ? 1 : 0;
}

PG_API float pg_voice_time(int n, float* length)
{
    Voice* v = voice_at(n);
    float at = 0;
    *length = 0;
    if (!v) return 0;
    ma_sound_get_length_in_seconds(&v->sound, length);
    ma_sound_get_cursor_in_seconds(&v->sound, &at);
    return at;
}

// --- всё вместе ------------------------------------------------------------------------------------------------
// silent — без колонок: для проверок. Звук тогда забирают через pg_audio_read
PG_API int pg_audio_open(int silent)
{
    if (opened) return 1;
    ma_engine_config c = ma_engine_config_init();
    c.channels = 2;
    c.sampleRate = RATE;
    c.noDevice = silent != 0;
    if (!silent)
    {
        ma_context_config about = ma_context_config_init();
        about.pulse.pApplicationName = "PG Engine";         // так игра называется в громкости системы
        about.jack.pClientName = "PG Engine";
        if (ma_context_init(NULL, 0, &about, &context) != MA_SUCCESS) return 0;
        c.pContext = &context;
    }
    if (ma_engine_init(&c, &engine) != MA_SUCCESS)
    {
        if (!silent) ma_context_uninit(&context);
        return 0;
    }
    opened = 1;
    silent_mode = silent;
    return pg_bus_add(-1) == 0;
}

PG_API void pg_audio_close(void)
{
    if (!opened) return;
    if (!silent_mode) ma_engine_stop(&engine);
    for (int i = 0; i < MAX_VOICES; i++) pg_voice_remove(i);
    for (int i = bus_count - 1; i >= 0; i--)
    {
        ma_node_uninit(&buses[i]->node, NULL);
        free(buses[i]->echo_line);
        free(buses[i]->chorus_line);
        free(buses[i]->room);
        free(buses[i]);
        buses[i] = NULL;
    }
    bus_count = 0;
    ma_engine_uninit(&engine);
    if (!silent_mode) ma_context_uninit(&context);
    opened = 0;
}

PG_API void pg_audio_run(int on)
{
    if (!opened || silent_mode) return;
    if (on) ma_engine_start(&engine);
    else ma_engine_stop(&engine);
}

PG_API void pg_audio_read(float* out, int frames)
{
    if (opened && silent_mode) ma_engine_read_pcm_frames(&engine, out, frames, NULL);
}

// картинка звука: самое громкое в каждом из count кусочков. Вернёт длину в секундах, 0 — не читается
PG_API float pg_sound_peaks(const char* path, float* out, int count, int* rate, int* channels)
{
    ma_decoder d;
    ma_decoder_config c = ma_decoder_config_init(ma_format_f32, 0, 0);
    memset(out, 0, count * sizeof(float));
#ifdef _WIN32
    wchar_t wide[4096];
    if (!MultiByteToWideChar(CP_UTF8, 0, path, -1, wide, 4096) || ma_decoder_init_file_w(wide, &c, &d) != MA_SUCCESS) return 0;
#else
    if (ma_decoder_init_file(path, &c, &d) != MA_SUCCESS) return 0;
#endif
    ma_uint64 all = 0, done = 0, got = 0;
    ma_decoder_get_length_in_pcm_frames(&d, &all);
    *rate = (int)d.outputSampleRate;
    *channels = (int)d.outputChannels;
    float block[4096];
    ma_uint32 most = 4096 / d.outputChannels;
    while (all && ma_decoder_read_pcm_frames(&d, block, most, &got) == MA_SUCCESS && got)
    {
        for (ma_uint64 i = 0; i < got; i++)
        {
            ma_uint64 at = (done + i) * count / all;
            for (ma_uint32 k = 0; k < d.outputChannels; k++)
            {
                float v = fabsf(block[i * d.outputChannels + k]);
                if (at < (ma_uint64)count && v > out[at]) out[at] = v;
            }
        }
        done += got;
    }
    ma_decoder_uninit(&d);
    return all ? (float)all / (float)*rate : 0;
}
