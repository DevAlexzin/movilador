#ifdef _WIN32
#include "check-win.h"
#else
#include "codec.c"
#endif
#include <assert.h>
#include <stdio.h>
#include <string.h>

int main(int argc, char **argv) {
    Decoder *a=media_open(1);
    assert(a && argc>=2);
    static uint8_t packet[1000000];
    FILE *sample=fopen(argv[1],"rb");
    assert(sample);
    int n=fread(packet,1,sizeof packet,sample),w=0,h=0;
    fclose(sample);
    for (int mode=0; mode<=2; mode+=2) {
        Decoder *v=media_open(mode);
        assert(v && media_decode(v,packet,n,&w,&h)==1);
        assert(w==640 && h==360);
        uint8_t *bitmap=av_malloc(w*h*4);
        assert(bitmap && media_pixels(v,bitmap,w*4,w,h));
        assert(bitmap[0]<10 && bitmap[1]<10 && bitmap[2]>230);
        assert(media_pixels(v,bitmap,(w/2)*4,w/2,h/2));
        assert(bitmap[0]<10 && bitmap[1]<10 && bitmap[2]>230);
        printf("HEVC %dx%d -> %dx%d (%s) BGR %d %d %d\n",w,h,w/2,h/2,media_video_gpu(v)?"D3D11":"CPU",
               bitmap[0],bitmap[1],bitmap[2]);
        size_t tight = 321 * 4 * 179;
        memset(bitmap, 0xa5, tight + 64);
        assert(media_pixels(v, bitmap, 321 * 4, 321, 179));
        for (size_t i = tight; i < tight + 64; ++i)
            assert(bitmap[i] == 0xa5);
        puts("HEVC 321x179: bitmap sin bytes de relleno");
        media_close(v);
        av_free(bitmap);
    }
    if(argc==3) {
        sample=fopen(argv[2],"rb");
        assert(sample);
        n=fread(packet,1,sizeof packet,sample);
        fclose(sample);
        assert(media_decode(a,packet,n,&w,&h)==1);
        int16_t pcm[2048];
        int bytes=media_pcm(a,pcm,sizeof pcm);
        printf("PCM %d bytes\n",bytes);
        assert(bytes==1920);
#ifdef _WIN32
        if (getenv("ALEX_TEST_AUDIO")) {
            void *player=NULL;
            int rc=sound_play(&player,a);
            printf("WinMM %d\n",rc);
            assert(rc==0 && player);
            sound_close(player);
        }
#endif
    }
    media_close(a);
}
