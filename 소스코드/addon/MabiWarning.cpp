#include "Tint.hpp"
#include "Panel.hpp"
namespace mw {
static void log(const char* s){reshade::log::message(reshade::log::level::info,s);}
static uint64_t tag(const void *data, size_t n) {
    auto p=static_cast<const uint8_t*>(data);
    uint64_t h=14695981039346656037ull;
    for(size_t i=0;i<n;i++) h=(h^p[i])*1099511628211ull;
    return h;
}
static std::shared_mutex shadersLock;
static std::unordered_map<uint64_t,uint64_t> shaders;
static uint64_t idof(void *key){
    if (!key) return 0;
    std::shared_lock guard(shadersLock);
    auto i=shaders.find(reinterpret_cast<uint64_t>(key));return i==shaders.end()?0:i->second;
}
static void initshader(device *dev,pipeline_layout,uint32_t count,const pipeline_subobject *items,pipeline object) noexcept {
    if(!object.handle || !items || dev->get_api()!=device_api::d3d11) return;
    try{for(uint32_t k=0;k<count;++k){
        auto &sub=items[k];
        if(!sub.data || !sub.count || (sub.type!=pipeline_subobject_type::pixel_shader && sub.type!=pipeline_subobject_type::vertex_shader))continue;
        auto &d=*static_cast<const shader_desc*>(sub.data); if(!d.code||!d.code_size) continue;
        auto id=tag(d.code,d.code_size);
        std::unique_lock guard(shadersLock);shaders[object.handle]=id;
    }}catch(...){}
}
static void delshader(device*,pipeline o) noexcept{try{std::unique_lock guard(shadersLock);shaders.erase(o.handle);}catch(...){}}

struct Render {
    effect_runtime* runtime=nullptr;
    ID3D11DeviceContext* context=nullptr;
    std::unique_ptr<Tint> tint;
    Options options;
    bool shared=false;
    unsigned reported=0;
    bool failed=false;
};
static Render mainView;
static Panel panel;
static std::atomic<ID3D11DeviceContext*> enabled{nullptr};
static bool readColor(effect_runtime *r, Options &cfg, bool &shared){
    if(!r->get_effects_state())return false;
    const char *fx="MabiWarning.fx";
    auto t=r->find_technique(fx,"MabiWarning");
    if(!t.handle||!r->get_technique_state(t))return false;
    auto get=[&](const char *name,float *value,unsigned n){
        auto field=r->find_uniform_variable(fx,name);if(!field.handle)return false;
        r->get_uniform_value_float(field,value,n);
        for(unsigned i=0;i<n;i++){
            if(!std::isfinite(value[i]))return false;
            value[i]=std::clamp(value[i],0.f,1.f);
        }
        return true;
    };
    shared=false; // Version 1.0 controls retain their original behavior.
    auto useShared=r->find_uniform_variable(fx,"MW_Shared");
    if (useShared.handle) r->get_uniform_value_bool(useShared,&shared,1);
    return get("MW_Early",cfg.early,3)&&get("MW_Full",cfg.full,3)&&get("MW_Level",&cfg.earlyLevel,1)
        &&get("MW_Strength",&cfg.strength,1);
}
static void ready(effect_runtime* rt) noexcept{
    if(rt->get_device()->get_api()!=device_api::d3d11)return;
    if(mainView.runtime)return;
    mainView.runtime=rt;
    mainView.context=reinterpret_cast<ID3D11DeviceContext*>(rt->get_command_queue()->get_native());
    panel.start();
    log("MabiShade: 1.5 D3D11 ready. Enable MabiShade in the ReShade Home tab.");
}
static void destroy(effect_runtime* rt) noexcept{
    if(rt!=mainView.runtime)return;
    enabled.store(nullptr);panel.stop();mainView=Render{};
}
static void present(effect_runtime *rt) noexcept{
    if(rt!=mainView.runtime)return;
    try{
        bool shared=false;
        Options cfg;
        panel.poll();
        bool available=!mainView.failed && readColor(rt,cfg,shared);
        bool on=available && panel.apply(cfg);
        if(on&&!mainView.tint){
            auto temp=std::make_unique<Tint>();
            if(!temp->initialize(mainView.context)){
                log("MabiShade: unsupported device context. Leaving game draws unchanged.");mainView.failed=true;on=false;
            } else mainView.tint=std::move(temp);
        }
        panel.status(available && !mainView.failed);
        if (on) {
            mainView.options=cfg;
            if (!enabled.load() || shared!=mainView.shared)
                log(shared ? "MabiShade: all shapes enabled (rectangle, circle, arc)." : "MabiShade: original measured rectangle layouts only.");
            mainView.shared=shared;
        }
        if((enabled.load()!=nullptr)!=on)log(on?"MabiShade: enabled. Only verified draws can change.":"MabiShade: disabled.");
        enabled.store(on?mainView.context:nullptr);
    }catch(...){enabled.store(nullptr);panel.status(false);}
}
// MMN/FX/FX_AreaIndicator. Matched directly to the local D3D11 variants
// _TYPE_RECTANGLE, _TYPE_ARC and _TYPE_CIRCLE. The debug variant and
// unrelated shaders are intentionally excluded, even with the same VS.
// No boss identifiers, scene-specific lists, traffic or game code changes.
static constexpr uint64_t arcPS = 0x6374c4227807c38bull;
static constexpr uint64_t circlePS = 0xbc45bab1a18f1045ull;
static constexpr uint64_t warningPS = 0x8038e144aa0b8eb8ull;
static constexpr uint64_t measuredVS = 0x1c3e4f43e4619742ull;

static bool texture(ID3D11DeviceContext* dc,UINT slot,D3D11_TEXTURE2D_DESC &info) {
    ComPtr<ID3D11ShaderResourceView> view;
    dc->PSGetShaderResources(slot,1,&view);
    if (!view) return false;
    ComPtr<ID3D11Resource> resource;
    view->GetResource(&resource);
    ComPtr<ID3D11Texture2D> tex;
    if (!resource || FAILED(resource.As(&tex))) return false;
    tex->GetDesc(&info);
    return true;
}

static bool measuredLayout(ID3D11DeviceContext* dc,const Args& a,D3D11_PRIMITIVE_TOPOLOGY tp) {
    if (!a.indexed || a.count!=36 || a.instances!=1 || tp!=D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST)
        return false;
    ComPtr<ID3D11VertexShader> vs;
    dc->VSGetShader(&vs,nullptr,nullptr);
    if (idof(vs.Get())!=measuredVS) return false;
    D3D11_TEXTURE2D_DESC pattern{},shape{};
    if (!texture(dc,1,pattern) || !texture(dc,2,shape)) return false;
    if (pattern.Width!=128 || pattern.Height!=128 || pattern.Format!=DXGI_FORMAT_BC7_UNORM_SRGB || pattern.MipLevels!=8)
        return false;
    return (shape.Width==256 && shape.Height==256 && shape.Format==DXGI_FORMAT_BC1_UNORM && shape.MipLevels==1) ||
           (shape.Width==4 && shape.Height==4 && shape.Format==DXGI_FORMAT_R8G8B8A8_UNORM_SRGB && shape.MipLevels==1);
}

enum class Match { none, measured, shared, arc, circle };
static Match classify(ID3D11DeviceContext* dc, const Args& a, bool shared) {
    if (!dc || !a.count || !a.instances) return Match::none;
    if (!shared && (!a.indexed || a.count!=36 || a.instances!=1)) return Match::none;
    ComPtr<ID3D11PixelShader> ps;
    dc->PSGetShader(&ps,nullptr,nullptr);
    const uint64_t id=idof(ps.Get());
    if (id!=warningPS && !(shared && (id==arcPS || id==circlePS))) return Match::none;
    D3D11_PRIMITIVE_TOPOLOGY tp{};
    dc->IAGetPrimitiveTopology(&tp);
    if (tp!=D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST && tp!=D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP)
        return Match::none;
    ComPtr<ID3D11BlendState> bs;
    dc->OMGetBlendState(&bs,nullptr,nullptr);
    if (!bs) return Match::none;
    D3D11_BLEND_DESC blend{};
    bs->GetDesc(&blend);
    const auto &b=blend.RenderTarget[0];
    if (!b.BlendEnable || b.SrcBlend!=D3D11_BLEND_SRC_ALPHA ||
        b.DestBlend!=D3D11_BLEND_INV_SRC_ALPHA || b.BlendOp!=D3D11_BLEND_OP_ADD)
        return Match::none;
    D3D11_TEXTURE2D_DESC depth{};
    if (!texture(dc,0,depth) || depth.Format!=DXGI_FORMAT_R32G8X24_TYPELESS ||
        !(depth.BindFlags&D3D11_BIND_DEPTH_STENCIL)) return Match::none;
    if (id==arcPS) return Match::arc;
    if (id==circlePS) return Match::circle;
    if (measuredLayout(dc,a,tp)) return Match::measured;
    return shared ? Match::shared : Match::none;
}
static bool validTarget(const D3D11_RENDER_TARGET_VIEW_DESC &v){
    return v.Format==DXGI_FORMAT_R11G11B10_FLOAT&&(v.ViewDimension==D3D11_RTV_DIMENSION_TEXTURE2DMS||v.ViewDimension==D3D11_RTV_DIMENSION_TEXTURE2D);
}
static bool draw(command_list *list,Args a) noexcept {
    auto dc=enabled.load(std::memory_order_relaxed);
    if(!dc||!a.count||!a.instances||reinterpret_cast<uint64_t>(dc)!=list->get_native())return false;
    static thread_local bool inside=false;
    if(inside)return false;
    bool submitted=false;
    try{
        const Match match=classify(dc,a,mainView.shared);
        if (match==Match::none) return false;
        ComPtr<ID3D11RenderTargetView> rtv;
        dc->OMGetRenderTargets(1,&rtv,nullptr);
        if(!rtv)return false;
        D3D11_RENDER_TARGET_VIEW_DESC desc{};rtv->GetDesc(&desc);
        if(!validTarget(desc))return false;
        inside=true;
        bool done=mainView.tint->dispatch(rtv.Get(), mainView.options,[&](){a.run(dc);submitted=true;});
        inside=false;
        if (done) {
            const unsigned bit=match==Match::arc ? 4u : match==Match::circle ? 2u : 1u;
            if (!(mainView.reported & bit)) {
                mainView.reported |= bit;
                log(bit==4u ? "MabiShade: arc color pass executed." :
                    bit==2u ? "MabiShade: circle color pass executed." :
                               "MabiShade: rectangle color pass executed.");
            }
        }
        return submitted;
    }catch(...){inside=false;enabled.store(nullptr);mainView.failed=true;return submitted;}
}
static bool plain(command_list* cl,uint32_t n,uint32_t i,uint32_t f,uint32_t base){return draw(cl,{false,n,i,f,0,base});}
static bool indexed(command_list* cl,uint32_t n,uint32_t i,uint32_t f,int32_t v,uint32_t base){return draw(cl,{true,n,i,f,v,base});}
}
extern "C" __declspec(dllexport) const char *NAME="MabiShade";
extern "C" __declspec(dllexport) const char *DESCRIPTION="D3D11 accessibility aid 1.5. Area indicators for rectangles, circles and arcs. See MabiShade on the Home tab.";
BOOL APIENTRY DllMain(HMODULE m,DWORD why,LPVOID){
    if(why==DLL_PROCESS_ATTACH){
        if(!reshade::register_addon(m))return FALSE;
        using ev=reshade::addon_event;
        reshade::register_event<ev::init_pipeline>(mw::initshader);
        reshade::register_event<ev::destroy_pipeline>(mw::delshader);
        reshade::register_event<ev::init_effect_runtime>(mw::ready);
        reshade::register_event<ev::destroy_effect_runtime>(mw::destroy);
        reshade::register_event<ev::reshade_present>(mw::present);
        reshade::register_event<ev::draw>(mw::plain);
        reshade::register_event<ev::draw_indexed>(mw::indexed);
    }else if(why==DLL_PROCESS_DETACH){reshade::unregister_addon(m);}
    return TRUE;
}


