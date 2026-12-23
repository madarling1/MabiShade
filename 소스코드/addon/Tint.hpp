// D3D11 color-only accessibility adjustment for specific, measured draw signatures.
// All drawing uses the original immediate context exposed by the ReShade SDK.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11_1.h>
#include <wrl/client.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cstdint>
#include <cstring>
#include <mutex>
#include <string>
#include <memory>
#include <cmath>
#include <shared_mutex>
#include <unordered_map>
#include <reshade.hpp>
#include "MW_vs.h"
#include "MW_ps1.h"
#include "MW_ps2.h"
#include "MW_ps4.h"
#include "MW_ps8.h"
using namespace reshade::api;
using Microsoft::WRL::ComPtr;
namespace mw {
struct Options{
    float early[3]={1,.94f,.02f};float earlyLevel=.60f;
    float full[3]={1,.95f,.015f};float strength=1;

};
static_assert(sizeof(Options)==32);
struct Args {
    bool indexed;
    uint32_t count,instances,first;
    int32_t base;uint32_t startInst;
    void run(ID3D11DeviceContext *dc) const noexcept {
        if(indexed){
            if(instances==1&&!startInst) dc->DrawIndexed(count,first,base);
            else dc->DrawIndexedInstanced(count,instances,first,base,startInst);
        } else {
            if(instances==1&&!startInst) dc->Draw(count,first);
            else dc->DrawInstanced(count,instances,first,startInst);
        }
    }
};
struct Surface {
    ComPtr<ID3D11Texture2D> tex;
    ComPtr<ID3D11ShaderResourceView> read;
    bool create(ID3D11Device *gpu, D3D11_TEXTURE2D_DESC desc, DXGI_FORMAT fmt){
        desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        desc.Usage=D3D11_USAGE_DEFAULT;
        desc.MiscFlags=0;
        desc.CPUAccessFlags=0;
        if(FAILED(gpu->CreateTexture2D(&desc,nullptr,tex.ReleaseAndGetAddressOf())))return false;
        D3D11_SHADER_RESOURCE_VIEW_DESC sv{};sv.Format=fmt;
        if(desc.SampleDesc.Count>1)sv.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2DMS;
        else {sv.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;sv.Texture2D.MipLevels=1;}
        return SUCCEEDED(gpu->CreateShaderResourceView(tex.Get(),&sv,read.ReleaseAndGetAddressOf()));
    }
};
struct Tint {
    ComPtr<ID3D11DeviceContext1> ctx;
    ComPtr<ID3D11Device1> gpu;
    ComPtr<ID3DDeviceContextState> isolated;
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> ps;
    ComPtr<ID3D11RasterizerState> rs;
    ComPtr<ID3D11Buffer> cb;
    Surface prior,after;
    D3D11_TEXTURE2D_DESC cached{};
    DXGI_FORMAT viewFormat=DXGI_FORMAT_UNKNOWN;
    bool initialize(ID3D11DeviceContext* dc){
        if(!dc||dc->GetType()!=D3D11_DEVICE_CONTEXT_IMMEDIATE||FAILED(dc->QueryInterface(IID_PPV_ARGS(&ctx))))return false;
        ComPtr<ID3D11Device> old;dc->GetDevice(&old);
        if(!old||FAILED(old.As(&gpu)))return false;
        const D3D_FEATURE_LEVEL level=gpu->GetFeatureLevel();
        if(level<D3D_FEATURE_LEVEL_11_0)return false;
        const UINT flags=gpu->GetCreationFlags()&D3D11_CREATE_DEVICE_SINGLETHREADED?D3D11_1_CREATE_DEVICE_CONTEXT_STATE_SINGLETHREADED:0;
        if(FAILED(gpu->CreateDeviceContextState(flags,&level,1,D3D11_SDK_VERSION,__uuidof(ID3D11Device),nullptr,&isolated)))return false;
        if(FAILED(gpu->CreateVertexShader(MW_vs,sizeof(MW_vs),nullptr,&vs)))return false;
        D3D11_RASTERIZER_DESC rd{};rd.FillMode=D3D11_FILL_SOLID;rd.CullMode=D3D11_CULL_NONE;rd.DepthClipEnable=TRUE;rd.MultisampleEnable=TRUE;
        if(FAILED(gpu->CreateRasterizerState(&rd,&rs)))return false;
        D3D11_BUFFER_DESC bd{};bd.ByteWidth=sizeof(Options);bd.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        return SUCCEEDED(gpu->CreateBuffer(&bd,nullptr,&cb));
    }
    bool images(const D3D11_TEXTURE2D_DESC& d,DXGI_FORMAT fmt){
        if(d.MipLevels!=1||d.ArraySize!=1||d.Width>5120||d.Height>2880||d.Width<128||d.Height<90)return false;
        if(cached.Width==d.Width&&cached.Height==d.Height&&cached.SampleDesc.Count==d.SampleDesc.Count&&cached.SampleDesc.Quality==d.SampleDesc.Quality&&cached.Format==d.Format&&viewFormat==fmt)return true;
        cached={};viewFormat=DXGI_FORMAT_UNKNOWN;ps.Reset();prior={};after={};
        const BYTE *code=nullptr;size_t bytes=0;
        switch(d.SampleDesc.Count){
            case 1:code=MW_ps1;bytes=sizeof(MW_ps1);break;
            case 2:code=MW_ps2;bytes=sizeof(MW_ps2);break;
            case 4:code=MW_ps4;bytes=sizeof(MW_ps4);break;
            case 8:code=MW_ps8;bytes=sizeof(MW_ps8);break;
            default:return false;
        }
        if(FAILED(gpu->CreatePixelShader(code,bytes,nullptr,&ps)))return false;
        if(!prior.create(gpu.Get(),d,fmt)||!after.create(gpu.Get(),d,fmt))return false;
        cached=d;viewFormat=fmt;return true;
    }
    template<class Draw>
    bool dispatch(ID3D11RenderTargetView* view, const Options& opts,Draw runOnce){
        if(!view||opts.strength<=0.0f||!isolated)return false;
        D3D11_RENDER_TARGET_VIEW_DESC rt{};view->GetDesc(&rt);
        if(rt.ViewDimension!=D3D11_RTV_DIMENSION_TEXTURE2D&&rt.ViewDimension!=D3D11_RTV_DIMENSION_TEXTURE2DMS)return false;
        ComPtr<ID3D11Resource> resource;view->GetResource(&resource);
        ComPtr<ID3D11Texture2D> dst;if(!resource||FAILED(resource.As(&dst)))return false;
        D3D11_TEXTURE2D_DESC desc{};dst->GetDesc(&desc);
        if(!images(desc,rt.Format))return false;
        // Use exactly one original draw, with game state intact. All post-processing
        // is isolated, and has no depth, stencil or UAV target.
        ID3D11DeviceContext1 *c=ctx.Get();
        c->CopyResource(prior.tex.Get(),dst.Get());
        runOnce();
        c->CopyResource(after.tex.Get(),dst.Get());
        ComPtr<ID3DDeviceContextState> previous;
        c->SwapDeviceContextState(isolated.Get(),&previous);
        const D3D11_VIEWPORT vp={0,0,(float)desc.Width,(float)desc.Height,0,1};
        c->RSSetState(rs.Get());c->RSSetViewports(1,&vp);
        c->OMSetRenderTargets(1,&view,nullptr);
        c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        c->VSSetShader(vs.Get(),nullptr,0);
        c->PSSetShader(ps.Get(),nullptr,0);
        c->UpdateSubresource(cb.Get(),0,nullptr,&opts,0,0);
        c->PSSetConstantBuffers(0,1,cb.GetAddressOf());
        ID3D11ShaderResourceView* srv[2]={prior.read.Get(),after.read.Get()};
        c->PSSetShaderResources(0,2,srv);
        c->Draw(3,0);
        c->OMSetRenderTargets(0,nullptr,nullptr);
        ID3D11ShaderResourceView* clear[2]={};c->PSSetShaderResources(0,2,clear);
        c->SwapDeviceContextState(previous.Get(),nullptr);
        return true;
    }
};

} // namespace mw

