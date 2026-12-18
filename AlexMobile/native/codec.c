// Alex Mobile, FFmpeg adapter. LGPL-2.1-or-later
#include <libavcodec/avcodec.h>
#include <libswscale/swscale.h>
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
    struct SwsContext *scale;
} Decoder;

API void media_close(Decoder *s) {
    if (!s) return;
    sws_freeContext(s->scale);
    av_frame_free(&s->frame);
    avcodec_free_context(&s->decoder);
    av_free(s);
}

API Decoder *media_open(int audio) {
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

API int media_pixels(Decoder *s, uint8_t *pixels, int stride, int w, int h) {
    AVFrame *f=s->frame;
    if (!pixels || w!=f->width || h!=f->height || w<=0 || h<=0 || stride<w*4) return 0;
    s->scale=sws_getCachedContext(s->scale,w,h,f->format,w,h,AV_PIX_FMT_BGRA,
                                   SWS_FAST_BILINEAR,NULL,NULL,NULL);
    uint8_t *planes[4]={pixels,NULL,NULL,NULL};
    int strides[4]={stride,0,0,0};
    return s->scale && sws_scale(s->scale,(const uint8_t *const*)f->data,f->linesize,
                                0,h,planes,strides)==h;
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
