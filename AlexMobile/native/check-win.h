#include <stdint.h>
#include <stdlib.h>
typedef void Decoder;
Decoder *media_open(int);
void media_close(Decoder *);
int media_decode(Decoder *,const uint8_t *,int,int *,int *);
int media_pixels(Decoder *,uint8_t *,int,int,int);
int media_video_gpu(Decoder *);
int media_pcm(Decoder *,int16_t *,int);
#define av_malloc malloc
#define av_free free
int sound_play(void **,Decoder *);
void sound_close(void *);
