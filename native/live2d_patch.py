from pathlib import Path

root = Path(r"C:\Users\36213\Desktop\GALGAME\third_party\CubismSdkForNative")
sample = root / "Samples/D3D11/Demo/proj.d3d11.cmake"
src = sample / "src"

# 1) CMake: drop DirectXTK include/link
cm = (sample / "CMakeLists.txt").read_text(encoding="utf-8")
old_cm = """# Add include path to framework.
target_include_directories(Framework PUBLIC ${DX_PATH}/Inc)
# Link libraries to framework.
target_link_libraries(Framework
  Live2DCubismCore
  ${DX_PATH}/Bin/Desktop_${MSVC_YEAR}/${DX_ARCH}/$<CONFIG>/DirectXTK.lib
  d3d11.lib
  d3dcompiler.lib
)
"""
new_cm = """# Add include path to framework.
target_link_libraries(Framework
  Live2DCubismCore
  d3d11.lib
  d3dcompiler.lib
)
"""
assert old_cm in cm
(sample / "CMakeLists.txt").write_text(cm.replace(old_cm, new_cm, 1), encoding="utf-8")

helper = r'''
#include <wincodec.h>
#include <vector>

static HRESULT CreateTextureFromPngWic(
    ID3D11Device* device,
    const wchar_t* path,
    bool premultiply,
    ID3D11Resource** outTexture,
    ID3D11ShaderResourceView** outView)
{
    Microsoft::WRL::ComPtr<IWICImagingFactory> factory;
    HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr,
        CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory));
    if (FAILED(hr)) return hr;

    Microsoft::WRL::ComPtr<IWICBitmapDecoder> decoder;
    hr = factory->CreateDecoderFromFilename(path, nullptr, GENERIC_READ,
        WICDecodeMetadataCacheOnDemand, &decoder);
    if (FAILED(hr)) return hr;

    Microsoft::WRL::ComPtr<IWICBitmapFrameDecode> frame;
    hr = decoder->GetFrame(0, &frame);
    if (FAILED(hr)) return hr;

    Microsoft::WRL::ComPtr<IWICFormatConverter> converter;
    hr = factory->CreateFormatConverter(&converter);
    if (FAILED(hr)) return hr;
    hr = converter->Initialize(frame.Get(), GUID_WICPixelFormat32bppBGRA,
        WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom);
    if (FAILED(hr)) return hr;

    UINT width = 0, height = 0;
    hr = converter->GetSize(&width, &height);
    if (FAILED(hr)) return hr;

    const UINT stride = width * 4;
    const UINT size = stride * height;
    std::vector<BYTE> pixels(size);
    hr = converter->CopyPixels(nullptr, stride, size, pixels.data());
    if (FAILED(hr)) return hr;

    if (premultiply)
    {
        for (UINT i = 0; i < size; i += 4)
        {
            const BYTE a = pixels[i + 3];
            pixels[i + 0] = static_cast<BYTE>(pixels[i + 0] * a / 255);
            pixels[i + 1] = static_cast<BYTE>(pixels[i + 1] * a / 255);
            pixels[i + 2] = static_cast<BYTE>(pixels[i + 2] * a / 255);
        }
    }

    D3D11_TEXTURE2D_DESC desc = {};
    desc.Width = width;
    desc.Height = height;
    desc.MipLevels = 1;
    desc.ArraySize = 1;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    desc.Usage = D3D11_USAGE_DEFAULT;
    desc.CPUAccessFlags = 0;

    D3D11_SUBRESOURCE_DATA data = {};
    data.pSysMem = pixels.data();
    data.SysMemPitch = stride;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> texture;
    hr = device->CreateTexture2D(&desc, &data, &texture);
    if (FAILED(hr)) return hr;

    hr = device->CreateShaderResourceView(texture.Get(), nullptr, outView);
    if (FAILED(hr)) return hr;
    *outTexture = texture.Detach();

    FILE* logFile = fopen("live2d.log", "a");
    if (logFile) { fprintf(logFile, "texture %ls %ux%u\n", path, width, height); fclose(logFile); }
    return S_OK;
}
'''

# 2) CubismTextureManager
p = src / "CubismTextureManager.cpp"
text = p.read_text(encoding="utf-8")
old_inc = """#include <wrl/client.h>



#include "CubismDirectXRenderer.hpp"
#include "LAppDefine.hpp"
#include "LAppPal.hpp"
"""
new_inc = """#include <wrl/client.h>
#include "CubismDirectXRenderer.hpp"
#include "LAppDefine.hpp"
#include "LAppPal.hpp"
""" + helper
assert old_inc in text
text = text.replace(old_inc, new_inc, 1)
old_call = """    HRESULT hr = S_OK;

    if (isPreMult)
    {
        hr = DirectX::CreateWICTextureFromFileEx(device,
            NULL,   // NULLにするとMIP=1となる
            wchrStr, maxSize,
            D3D11_USAGE_DYNAMIC,
            D3D11_BIND_SHADER_RESOURCE,
            D3D11_CPU_ACCESS_WRITE,
            0,
            DirectX::WIC_LOADER_DEFAULT,
            &texture, &textureView);
    }
    else
    {
        hr = DirectX::CreateWICTextureFromFileEx(device,
            context,
            wchrStr, maxSize,
            D3D11_USAGE_DEFAULT,
            D3D11_BIND_SHADER_RESOURCE,
            0,
            0,
            DirectX::WIC_LOADER_DEFAULT,
            &texture, &textureView);
    }
"""
new_call = """    HRESULT hr = CreateTextureFromPngWic(device, wchrStr, isPreMult,
        &texture, &textureView);
"""
assert old_call in text
text = text.replace(old_call, new_call, 1)
p.write_text(text, encoding="utf-8")

# 3) LAppTextureManager header
h = src / "LAppTextureManager.hpp"
ht = h.read_text(encoding="utf-8")
ht = ht.replace("#include <WICTextureLoader.h>\n", "", 1)
h.write_text(ht, encoding="utf-8")

# 4) LAppTextureManager cpp
p = src / "LAppTextureManager.cpp"
text = p.read_text(encoding="utf-8")
old_inc = """#include "LAppTextureManager.hpp"
#include "LAppDefine.hpp"
#include "LAppPal.hpp"
#include "LAppDelegate.hpp"
"""
new_inc = old_inc + helper
assert old_inc in text
text = text.replace(old_inc, new_inc, 1)
old_call = """    HRESULT hr = S_OK;

    if(isPreMult)
    {
        hr = DirectX::CreateWICTextureFromFileEx(device,
            NULL,   // NULLにするとMIP=1となる
            wchrStr, maxSize,
            D3D11_USAGE_DYNAMIC,
            D3D11_BIND_SHADER_RESOURCE,
            D3D11_CPU_ACCESS_WRITE,
            0,
            DirectX::WIC_LOADER_DEFAULT,
            &texture, &textureView);
    }
    else
    {
        hr = DirectX::CreateWICTextureFromFileEx(device,
            context,
            wchrStr, maxSize,
            D3D11_USAGE_DEFAULT,
            D3D11_BIND_SHADER_RESOURCE,
            0,
            0,
            DirectX::WIC_LOADER_DEFAULT,
            &texture, &textureView);
    }
"""
new_call = """    HRESULT hr = CreateTextureFromPngWic(device, wchrStr, isPreMult,
        &texture, &textureView);
"""
assert old_call in text
text = text.replace(old_call, new_call, 1)
p.write_text(text, encoding="utf-8")

# 5) logging in LAppModel
p = src / "LAppModel.cpp"
text = p.read_text(encoding="utf-8")
anchor = "    _modelHomeDir = dir;\n"
if "LoadAssets dir=" not in text:
    text = text.replace(anchor, anchor + '    { FILE* lf = fopen("live2d.log", "a"); if (lf) { fprintf(lf, "LoadAssets dir=%s file=%s\\n", dir, fileName); fclose(lf); } }\n', 1)
    anchor2 = "    SetupTextures();\n"
    text = text.replace(anchor2, anchor2 + '    { FILE* lf = fopen("live2d.log", "a"); if (lf) { fprintf(lf, "SetupTextures done\\n"); fclose(lf); } }\n', 1)
    p.write_text(text, encoding="utf-8")

# 6) logging in LAppLive2DManager
p = src / "LAppLive2DManager.cpp"
text = p.read_text(encoding="utf-8")
anchor = "    qsort(_modelDir.GetPtr(), _modelDir.GetSize(), sizeof(csmString), CompareCsmString);\n"
if "modelCount=" not in text:
    text = text.replace(anchor, anchor + '    { FILE* lf = fopen("live2d.log", "a"); if (lf) { fprintf(lf, "modelCount=%u\\n", static_cast<unsigned>(_modelDir.GetSize())); fclose(lf); } }\n', 1)
    p.write_text(text, encoding="utf-8")

# 7) Force WinMain through /OPT:REF
main = src / "main.cpp"
mt = main.read_text(encoding="utf-8")
if '#pragma comment(linker' not in mt:
    mt = mt.replace('#include <windows.h>', '#include <windows.h>\n#pragma comment(linker, "/include:WinMain")', 1)
    main.write_text(mt, encoding="utf-8")

print("patched fresh SDK")
