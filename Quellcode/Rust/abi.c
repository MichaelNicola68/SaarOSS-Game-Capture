// Typed adapter to NVENC 12.1, x64 only. No driver import library or CUDA SDK.
// Use the header's portable ABI typedefs for GUID/RECT. MS x64 calling convention.
// All fields are zero-initialized in aligned storage allocated by Rust.
#include "nvEncodeAPI.h"
typedef struct {
    NV_ENCODE_API_FUNCTION_LIST f;
    void *session;
    NV_ENC_REGISTER_RESOURCE reg;
    NV_ENC_CREATE_BITSTREAM_BUFFER bits;
    NV_ENC_INITIALIZE_PARAMS init;
    NV_ENC_PRESET_CONFIG preset;
    NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS open;
    NV_ENC_MAP_INPUT_RESOURCE map;
    NV_ENC_PIC_PARAMS pic;
    NV_ENC_LOCK_BITSTREAM lock;
} Api;
unsigned abi_size(void){ return sizeof(Api); }
int abi_open(Api *a, NVENCSTATUS (*create)(NV_ENCODE_API_FUNCTION_LIST*),void *dev){
    a->f.version=NV_ENCODE_API_FUNCTION_LIST_VER;
    int e=create(&a->f); if(e)return e;
    a->open.version=NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS_VER;
    a->open.apiVersion=NVENCAPI_VERSION;
    a->open.deviceType=NV_ENC_DEVICE_TYPE_DIRECTX;
    a->open.device=dev;
    return a->f.nvEncOpenEncodeSessionEx(&a->open,&a->session);
}
int abi_init(Api *a,unsigned w,unsigned h,unsigned fps,unsigned rate,unsigned av1){
    NV_ENC_INITIALIZE_PARAMS *p=&a->init;
    p->version=NV_ENC_INITIALIZE_PARAMS_VER;
    p->encodeGUID=av1?NV_ENC_CODEC_AV1_GUID:NV_ENC_CODEC_HEVC_GUID;
    p->presetGUID=NV_ENC_PRESET_P3_GUID;
    p->tuningInfo=NV_ENC_TUNING_INFO_LOW_LATENCY;
    p->encodeWidth=p->darWidth=w;
    p->encodeHeight=p->darHeight=h;
    p->frameRateNum=fps; p->frameRateDen=1;
    p->enablePTD=1;
    a->preset.version=NV_ENC_PRESET_CONFIG_VER;
    NV_ENC_CONFIG *c=&a->preset.presetCfg;
    c->version=NV_ENC_CONFIG_VER;
    int e=a->f.nvEncGetEncodePresetConfigEx(a->session,p->encodeGUID,p->presetGUID,p->tuningInfo,&a->preset);
    if(e)return e;
    c->profileGUID=av1?NV_ENC_AV1_PROFILE_MAIN_GUID:NV_ENC_HEVC_PROFILE_MAIN_GUID;
    c->gopLength=fps;
    c->frameIntervalP=1;
    c->frameFieldMode=NV_ENC_PARAMS_FRAME_FIELD_MODE_FRAME;
    c->rcParams.rateControlMode=NV_ENC_PARAMS_RC_CBR;
    c->rcParams.averageBitRate=c->rcParams.maxBitRate=rate;
    c->rcParams.vbvBufferSize=2*rate;
    c->rcParams.enableLookahead=0;
    c->rcParams.lookaheadDepth=0;
    c->rcParams.zeroReorderDelay=1;
    if(av1){
        NV_ENC_CONFIG_AV1 *v=&c->encodeCodecConfig.av1Config;
        v->chromaFormatIDC=1;
        v->idrPeriod=fps;
        v->repeatSeqHdr=1;
        v->colorPrimaries=NV_ENC_VUI_COLOR_PRIMARIES_BT709;
        v->transferCharacteristics=NV_ENC_VUI_TRANSFER_CHARACTERISTIC_BT709;
        v->matrixCoefficients=NV_ENC_VUI_MATRIX_COEFFS_BT709;
        p->encodeConfig=c;
        return a->f.nvEncInitializeEncoder(a->session,p);
    }
    NV_ENC_CONFIG_HEVC *v=&c->encodeCodecConfig.hevcConfig;
    v->chromaFormatIDC=1;
    v->idrPeriod=fps;
    v->repeatSPSPPS=1;
    v->hevcVUIParameters.videoSignalTypePresentFlag=1;
    v->hevcVUIParameters.videoFormat=NV_ENC_VUI_VIDEO_FORMAT_UNSPECIFIED;
    v->hevcVUIParameters.videoFullRangeFlag=0;
    v->hevcVUIParameters.colourDescriptionPresentFlag=1;
    v->hevcVUIParameters.colourPrimaries=NV_ENC_VUI_COLOR_PRIMARIES_BT709;
    v->hevcVUIParameters.transferCharacteristics=NV_ENC_VUI_TRANSFER_CHARACTERISTIC_BT709;
    v->hevcVUIParameters.colourMatrix=NV_ENC_VUI_MATRIX_COEFFS_BT709;
    p->encodeConfig=c;
    return a->f.nvEncInitializeEncoder(a->session,p);
}
int abi_register(Api *a,void *texture){
    NV_ENC_REGISTER_RESOURCE *r=&a->reg;
    r->version=NV_ENC_REGISTER_RESOURCE_VER;
    r->resourceType=NV_ENC_INPUT_RESOURCE_TYPE_DIRECTX;
    r->resourceToRegister=texture;
    r->width=a->init.encodeWidth; r->height=a->init.encodeHeight;
    r->bufferFormat=NV_ENC_BUFFER_FORMAT_NV12;
    r->bufferUsage=NV_ENC_INPUT_IMAGE;
    return a->f.nvEncRegisterResource(a->session,r);
}
int abi_buffer(Api *a){
    a->bits.version=NV_ENC_CREATE_BITSTREAM_BUFFER_VER;
    return a->f.nvEncCreateBitstreamBuffer(a->session,&a->bits);
}
int abi_map(Api *a){
    a->map.version=NV_ENC_MAP_INPUT_RESOURCE_VER;
    a->map.registeredResource=a->reg.registeredResource;
    a->map.mappedResource=0;
    return a->f.nvEncMapInputResource(a->session,&a->map);
}
int abi_encode(Api *a,unsigned index,unsigned key){
    NV_ENC_PIC_PARAMS *p=&a->pic;
    p->version=NV_ENC_PIC_PARAMS_VER;
    p->inputWidth=a->reg.width; p->inputHeight=a->reg.height;
    p->inputBuffer=a->map.mappedResource;
    p->outputBitstream=a->bits.bitstreamBuffer;
    p->bufferFmt=NV_ENC_BUFFER_FORMAT_NV12;
    p->pictureStruct=NV_ENC_PIC_STRUCT_FRAME;
    p->frameIdx=index;
    p->inputTimeStamp=index;
    p->inputDuration=1;
    p->encodePicFlags=key?(NV_ENC_PIC_FLAG_FORCEIDR | NV_ENC_PIC_FLAG_OUTPUT_SPSPPS):0;
    return a->f.nvEncEncodePicture(a->session,p);
}
int abi_lock(Api *a,void **ptr,unsigned *len){
    a->lock.version=NV_ENC_LOCK_BITSTREAM_VER;
    a->lock.outputBitstream=a->bits.bitstreamBuffer;
    int e=a->f.nvEncLockBitstream(a->session,&a->lock);
    if(!e){*ptr=a->lock.bitstreamBufferPtr;*len=a->lock.bitstreamSizeInBytes;}
    return e;
}
int abi_unlock(Api *a){return a->f.nvEncUnlockBitstream(a->session,a->bits.bitstreamBuffer);}
int abi_unmap(Api *a){return a->f.nvEncUnmapInputResource(a->session,a->map.mappedResource);}
void abi_destroy(Api *a,unsigned phase){
    if(phase>=4)a->f.nvEncDestroyBitstreamBuffer(a->session,a->bits.bitstreamBuffer);
    if(phase>=3)a->f.nvEncUnregisterResource(a->session,a->reg.registeredResource);
    if(phase>=1)a->f.nvEncDestroyEncoder(a->session);
}
