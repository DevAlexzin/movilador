// Alex Mobile, FFmpeg adapter. LGPL-2.1-or-later
#include <libavcodec/avcodec.h>
#include <libswscale/swscale.h>
#include <libavutil/hwcontext.h>
#include <libavutil/mem.h>
#include <string.h>
#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API
#endif

typedef struct {
    AVCodecContext *decoder;
    AVFrame *frame;
    AVFrame *download;
    AVFrame *output;
    struct SwsContext *scale;
} Decoder;

API void media_close(Decoder *s) {
    if (!s) return;
    sws_freeContext(s->scale);
    av_frame_free(&s->output);
    av_frame_free(&s->download);
    av_frame_free(&s->frame);
    avcodec_free_context(&s->decoder);
    av_free(s);
}

static enum AVPixelFormat video_format(AVCodecContext *d, const enum AVPixelFormat *formats) {
    for (const enum AVPixelFormat *f = formats; *f != AV_PIX_FMT_NONE; ++f)
        if (*f == AV_PIX_FMT_D3D11) return *f;
    return avcodec_default_get_format(d, formats);
}

// Mode 0: CPU video, 1: audio, 2: automatic video.
API Decoder *media_open(int mode) {
    int audio = mode == 1;
    const AVCodec *codec = avcodec_find_decoder(audio ? AV_CODEC_ID_AAC : AV_CODEC_ID_HEVC);
    Decoder *s = av_mallocz(sizeof(*s));
    if (!s || !codec) goto fail;
    s->decoder = avcodec_alloc_context3(codec);
    s->frame = av_frame_alloc();
    if (!s->decoder || !s->frame) goto fail;
    AVCodecContext *d = s->decoder;
    if (audio) {
        // CoreDevice AAC-ELD, 48 kHz, stereo, 480 samples.
        static const uint8_t asc[] = {0xf8,0xe6,0x50,0x00};
        d->extradata = av_mallocz(sizeof asc + AV_INPUT_BUFFER_PADDING_SIZE);
        if (!d->extradata) goto fail;
        memcpy(d->extradata, asc, sizeof asc);
        d->extradata_size = sizeof asc;
        d->sample_rate = 48000;
    } else {
        d->max_pixels = 4096*4096;
        d->flags |= AV_CODEC_FLAG_LOW_DELAY;
        d->thread_count = 4;
        d->thread_type = FF_THREAD_SLICE;
        if (mode == 2) {
            s->download = av_frame_alloc();
            if (s->download && av_hwdevice_ctx_create(&d->hw_device_ctx, AV_HWDEVICE_TYPE_D3D11VA,
                                                     NULL, NULL, 0) == 0)
                d->get_format = video_format;
        }
    }
    if (avcodec_open2(d, codec, NULL) == 0) return s;
fail:
    media_close(s);
    return NULL;
}

API int media_decode(Decoder *s, const uint8_t *bytes, int len, int *width, int *height) {
    if (!s || !bytes || len<=0 || len>16777216) return -1;
    AVPacket *p = av_packet_alloc();
    if (!p || av_new_packet(p,len)<0) { av_packet_free(&p); return -1; }
    memcpy(p->data,bytes,len);
    int err = avcodec_send_packet(s->decoder,p);
    av_packet_free(&p);
    if (err<0) return -1;
    err=avcodec_receive_frame(s->decoder,s->frame);
    if (err==AVERROR(EAGAIN)) return 0;
    if (err<0) return -1;
    *width=s->frame->width;
    *height=s->frame->height;
    return 1;
}

API int media_video_gpu(Decoder *s) {
    return s && s->frame->format == AV_PIX_FMT_D3D11;
}

API int media_pixels(Decoder *s, uint8_t *pixels, int stride, int w, int h) {
    if (!s || !pixels || w <= 0 || h <= 0 || w > 8192 || stride < w * 4) return 0;
    AVFrame *f=s->frame;
    if (w > f->width || h > f->height) return 0;
    if (media_video_gpu(s)) {
        av_frame_unref(s->download);
        if (av_hwframe_transfer_data(s->download, f, 0) < 0) return 0;
        f = s->download;
    }
    // A WinForms bitmap may have only four-byte row alignment. Give swscale its own
    // aligned frame and copy only the visible pixel bytes into the bitmap.
    if (!s->output || s->output->width != w || s->output->height != h) {
        av_frame_free(&s->output);
        s->output = av_frame_alloc();
        if (!s->output) return 0;
        s->output->format = AV_PIX_FMT_BGRA;
        s->output->width = w;
        s->output->height = h;
        if (av_frame_get_buffer(s->output, 32) < 0) {
            av_frame_free(&s->output);
            return 0;
        }
    }
    s->scale = sws_getCachedContext(s->scale, f->width, f->height, f->format, w, h, AV_PIX_FMT_BGRA,
                                    SWS_FAST_BILINEAR, NULL, NULL, NULL);
    if (!s->scale || sws_scale(s->scale, (const uint8_t *const *)f->data, f->linesize,
                               0, f->height, s->output->data, s->output->linesize) != h)
        return 0;
    for (int row = 0; row < h; ++row)
        memcpy(pixels + (size_t)row * stride,
               s->output->data[0] + (size_t)row * s->output->linesize[0], (size_t)w * 4);
    return 1;
}

API int media_pcm(Decoder *s, int16_t *pcm, int capacity) {
    AVFrame *f=s->frame;
    if (f->format!=AV_SAMPLE_FMT_FLTP || f->sample_rate!=48000 ||
        f->ch_layout.nb_channels!=2 || f->nb_samples>capacity/4) return 0;
    for (int i=0;i<f->nb_samples;i++) for (int ch=0;ch<2;ch++) {
        float v=((float*)f->data[ch])[i];
        pcm[2*i+ch]=v>=1 ? 32767 : v<=-1 ? -32768 : (int16_t)(32767*v);
    }
    return f->nb_samples*4;
}

#ifdef _WIN32
#include <windows.h>
#include <mmsystem.h>

// Each header and its PCM storage stay pinned until WinMM returns the buffer.
typedef struct {
    HWAVEOUT device;
    WAVEHDR headers[6];
    int16_t pcm[6][4096];
    unsigned next;
} Player;

API void sound_close(Player *p) {
    if (!p) return;
    waveOutReset(p->device);
    for (unsigned i=0; i<6; ++i)
        if (p->headers[i].dwFlags & WHDR_PREPARED)
            waveOutUnprepareHeader(p->device,&p->headers[i],sizeof(WAVEHDR));
    if (waveOutClose(p->device)==MMSYSERR_NOERROR) av_free(p);
}

API int sound_play(Player **slot, Decoder *audio) {
    if (!slot || !audio) return -1;
    if (!*slot) {
        WAVEFORMATEX fmt={WAVE_FORMAT_PCM,2,48000,192000,4,16,0};
        Player *p=av_mallocz(sizeof(*p));
        if (!p) return MMSYSERR_NOMEM;
        MMRESULT err=waveOutOpen(&p->device,WAVE_MAPPER,&fmt,0,0,CALLBACK_NULL);
        if (err) { av_free(p); return err; }
        *slot=p;
    }
    Player *p=*slot;
    unsigned i=p->next;
    WAVEHDR *h=&p->headers[i];
    if (h->dwFlags & WHDR_INQUEUE) return 0;
    MMRESULT err;
    if (h->dwFlags & WHDR_PREPARED) {
        err=waveOutUnprepareHeader(p->device,h,sizeof(*h));
        if (err) return err;
    }
    int length=media_pcm(audio,p->pcm[i],sizeof(p->pcm[i]));
    if (!length) return -1;
    memset(h,0,sizeof(*h));
    h->lpData=(LPSTR)p->pcm[i];
    h->dwBufferLength=length;
    err=waveOutPrepareHeader(p->device,h,sizeof(*h));
    if (!err) err=waveOutWrite(p->device,h,sizeof(*h));
    if (!err) p->next=(i+1)%6;
    return err;
}
#endif
