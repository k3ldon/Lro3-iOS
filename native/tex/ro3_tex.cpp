#include <stdint.h>
#include <stddef.h>
#include <string.h>
#include <math.h>
#include <vector>
#include <algorithm>

#define BCDEC_STATIC
#define BCDEC_IMPLEMENTATION
#include "bcdec.h"
#include "crn_decomp.h"
#include "etcpak/ProcessRGB.hpp"

static void decode_bc_level(int fmt, const uint8_t* src, int w, int h, uint8_t* dst)
{
    int bx = (w + 3) / 4;
    int by = (h + 3) / 4;
    int bpb = (fmt == 10) ? 8 : 16;
    const uint8_t* p = src;
    uint8_t tmp[64];
    float ftmp[48];

    auto tonemap = [](float v) -> uint8_t {
        if (v <= 0.0f) return 0;
        v = v / (1.0f + v);
        v = powf(v, 1.0f / 2.2f);
        int iv = (int)(v * 255.0f + 0.5f);
        return (uint8_t)(iv < 0 ? 0 : (iv > 255 ? 255 : iv));
    };

    for (int y = 0; y < by; y++)
    {
        int py = y * 4;
        int rows = std::min(4, h - py);
        for (int x = 0; x < bx; x++)
        {
            if (fmt == 10)
                bcdec_bc1(p, tmp, 16);
            else if (fmt == 12)
                bcdec_bc3(p, tmp, 16);
            else if (fmt == 24)
            {
                bcdec_bc6h_float(p, ftmp, 12, 0);
                for (int k = 0; k < 16; k++)
                {
                    tmp[k * 4 + 0] = tonemap(ftmp[k * 3 + 0]);
                    tmp[k * 4 + 1] = tonemap(ftmp[k * 3 + 1]);
                    tmp[k * 4 + 2] = tonemap(ftmp[k * 3 + 2]);
                    tmp[k * 4 + 3] = 255;
                }
            }
            else
                bcdec_bc7(p, tmp, 16);
            p += bpb;

            int px = x * 4;
            int cols = std::min(4, w - px);
            for (int r = 0; r < rows; r++)
            {
                memcpy(dst + ((size_t)(py + r) * w + px) * 4, tmp + r * 16, (size_t)cols * 4);
            }
        }
    }
}

static void rgba_to_bgra_inplace(uint8_t* px, size_t pixel_count)
{
    for (size_t i = 0; i < pixel_count; i++)
    {
        uint8_t r = px[0];
        px[0] = px[2];
        px[2] = r;
        px += 4;
    }
}

static uint32_t encode_etc2_level(int unity_etc_fmt, uint8_t* rgba, int mw, int mh, uint8_t* dst, std::vector<uint8_t>& pad_buf)
{
    int pw = (mw + 3) & ~3;
    int ph = (mh + 3) & ~3;
    uint32_t blocks = (uint32_t)((pw / 4) * (ph / 4));
    uint32_t bpb = (unity_etc_fmt == 45) ? 8U : 16U;

    const uint32_t* src_ptr;
    if (pw == mw && ph == mh)
    {
        rgba_to_bgra_inplace(rgba, (size_t)mw * (size_t)mh);
        src_ptr = reinterpret_cast<const uint32_t*>(rgba);
    }
    else
    {
        size_t need = (size_t)pw * (size_t)ph * 4;
        if (pad_buf.size() < need) pad_buf.resize(need);
        uint8_t* p = pad_buf.data();
        for (int y = 0; y < ph; y++)
        {
            int sy = std::min(y, mh - 1);
            for (int x = 0; x < pw; x++)
            {
                int sx = std::min(x, mw - 1);
                const uint8_t* s = rgba + ((size_t)sy * mw + sx) * 4;
                p[0] = s[2];
                p[1] = s[1];
                p[2] = s[0];
                p[3] = s[3];
                p += 4;
            }
        }
        src_ptr = reinterpret_cast<const uint32_t*>(pad_buf.data());
    }

    if (unity_etc_fmt == 45)
        CompressEtc2Rgb(src_ptr, reinterpret_cast<uint64_t*>(dst), blocks, (size_t)pw, false);
    else
        CompressEtc2Rgba(src_ptr, reinterpret_cast<uint64_t*>(dst), blocks, (size_t)pw, false);

    return blocks * bpb;
}

extern "C" uint32_t ro3_calc_rgba_size(int width, int height, int mip_count)
{
    if (width <= 0 || height <= 0) return 0;
    if (mip_count < 1) mip_count = 1;
    uint64_t total = 0;
    int w = width, h = height;
    for (int m = 0; m < mip_count; m++)
    {
        total += (uint64_t)w * (uint64_t)h * 4ULL;
        if (w == 1 && h == 1) break;
        w = std::max(1, w >> 1);
        h = std::max(1, h >> 1);
    }
    return (total > 0x7FFFFFFFULL) ? 0 : (uint32_t)total;
}

extern "C" uint32_t ro3_calc_out_size(int src_fmt, int width, int height, int mip_count, int* out_unity_fmt)
{
    if (width <= 0 || height <= 0) return 0;
    if (mip_count < 1) mip_count = 1;

    bool use_etc2 = (width % 4 == 0) && (height % 4 == 0);
    int target_fmt = 4;
    if (use_etc2)
        target_fmt = (src_fmt == 10 || src_fmt == 24 || src_fmt == 28) ? 45 : 47;

    if (out_unity_fmt) *out_unity_fmt = target_fmt;
    if (target_fmt == 4) return ro3_calc_rgba_size(width, height, mip_count);

    uint64_t total = 0;
    uint32_t bpb = (target_fmt == 45) ? 8ULL : 16ULL;
    int w = width, h = height;
    for (int m = 0; m < mip_count; m++)
    {
        int bx = (w + 3) / 4;
        int by = (h + 3) / 4;
        total += (uint64_t)bx * (uint64_t)by * bpb;
        if (w == 1 && h == 1) break;
        w = std::max(1, w >> 1);
        h = std::max(1, h >> 1);
    }
    return (total > 0x7FFFFFFFULL) ? 0 : (uint32_t)total;
}

extern "C" int ro3_decode_texture(
    int fmt,
    const uint8_t* src,
    uint32_t src_len,
    int width,
    int height,
    int mip_count,
    uint8_t* dst,
    uint32_t dst_cap,
    int* out_mip_count)
{
    if (!src || !dst || width <= 0 || height <= 0) return -1;
    if (mip_count < 1) mip_count = 1;

    if (fmt == 28 || fmt == 29)
    {
        crnd::crn_texture_info ti;
        ti.m_struct_size = sizeof(ti);
        if (!crnd::crnd_get_texture_info(src, src_len, &ti)) return -2;

        int inner_fmt = (ti.m_format == cCRNFmtDXT1) ? 10 : 12;
        int bpb = (inner_fmt == 10) ? 8 : 16;
        int levels = std::min(mip_count, (int)ti.m_levels);
        if (levels < 1) levels = 1;

        auto ctx = crnd::crnd_unpack_begin(src, src_len);
        if (!ctx) return -3;

        std::vector<uint8_t> dxt_buf;
        uint32_t dst_off = 0;
        int actual_mips = 0;

        for (int m = 0; m < levels; m++)
        {
            int mw = std::max(1, width >> m);
            int mh = std::max(1, height >> m);
            uint32_t lvl_rgba = (uint32_t)mw * (uint32_t)mh * 4U;
            if (dst_off + lvl_rgba > dst_cap) break;

            int bx = (mw + 3) / 4;
            int by = (mh + 3) / 4;
            uint32_t row_pitch = (uint32_t)bx * (uint32_t)bpb;
            uint32_t lvl_bytes = row_pitch * (uint32_t)by;
            if (dxt_buf.size() < lvl_bytes) dxt_buf.resize(lvl_bytes);

            void* p_dst = dxt_buf.data();
            if (!crnd::crnd_unpack_level(ctx, &p_dst, lvl_bytes, row_pitch, (crnd::uint32)m))
                break;

            decode_bc_level(inner_fmt, dxt_buf.data(), mw, mh, dst + dst_off);
            dst_off += lvl_rgba;
            actual_mips++;
            if (mw == 1 && mh == 1) break;
        }

        crnd::crnd_unpack_end(ctx);
        if (actual_mips == 0) return -4;
        if (out_mip_count) *out_mip_count = actual_mips;
        return (int)dst_off;
    }

    if (fmt != 10 && fmt != 12 && fmt != 24 && fmt != 25) return -5;

    int bpb = (fmt == 10) ? 8 : 16;
    uint32_t src_off = 0;
    uint32_t dst_off = 0;
    int actual_mips = 0;

    for (int m = 0; m < mip_count; m++)
    {
        int mw = std::max(1, width >> m);
        int mh = std::max(1, height >> m);
        int bx = (mw + 3) / 4;
        int by = (mh + 3) / 4;
        uint32_t lvl_src = (uint32_t)bx * (uint32_t)by * (uint32_t)bpb;
        uint32_t lvl_rgba = (uint32_t)mw * (uint32_t)mh * 4U;

        if (src_off + lvl_src > src_len || dst_off + lvl_rgba > dst_cap)
            break;

        decode_bc_level(fmt, src + src_off, mw, mh, dst + dst_off);
        src_off += lvl_src;
        dst_off += lvl_rgba;
        actual_mips++;
        if (mw == 1 && mh == 1) break;
    }

    if (actual_mips == 0) return -6;
    if (out_mip_count) *out_mip_count = actual_mips;
    return (int)dst_off;
}

extern "C" int ro3_transcode_texture(
    int src_fmt,
    const uint8_t* src,
    uint32_t src_len,
    int width,
    int height,
    int mip_count,
    uint8_t* dst,
    uint32_t dst_cap,
    int* out_unity_fmt,
    int* out_mip_count)
{
    int target_fmt = 4;
    ro3_calc_out_size(src_fmt, width, height, mip_count, &target_fmt);
    if (out_unity_fmt) *out_unity_fmt = target_fmt;

    if (target_fmt == 4)
        return ro3_decode_texture(src_fmt, src, src_len, width, height, mip_count, dst, dst_cap, out_mip_count);

    if (!src || !dst || width <= 0 || height <= 0) return -1;
    if (mip_count < 1) mip_count = 1;

    uint32_t bpb_out = (target_fmt == 45) ? 8U : 16U;
    std::vector<uint8_t> rgba_buf;
    std::vector<uint8_t> pad_buf;
    uint32_t dst_off = 0;
    int actual_mips = 0;

    if (src_fmt == 28 || src_fmt == 29)
    {
        crnd::crn_texture_info ti;
        ti.m_struct_size = sizeof(ti);
        if (!crnd::crnd_get_texture_info(src, src_len, &ti)) return -2;

        int inner_fmt = (ti.m_format == cCRNFmtDXT1) ? 10 : 12;
        int bpb_in = (inner_fmt == 10) ? 8 : 16;
        int levels = std::min(mip_count, (int)ti.m_levels);
        if (levels < 1) levels = 1;

        auto ctx = crnd::crnd_unpack_begin(src, src_len);
        if (!ctx) return -3;

        std::vector<uint8_t> dxt_buf;
        for (int m = 0; m < levels; m++)
        {
            int mw = std::max(1, width >> m);
            int mh = std::max(1, height >> m);
            int bx = (mw + 3) / 4;
            int by = (mh + 3) / 4;
            uint32_t lvl_out = (uint32_t)bx * (uint32_t)by * bpb_out;
            if (dst_off + lvl_out > dst_cap) break;

            uint32_t row_pitch = (uint32_t)bx * (uint32_t)bpb_in;
            uint32_t lvl_in = row_pitch * (uint32_t)by;
            if (dxt_buf.size() < lvl_in) dxt_buf.resize(lvl_in);

            void* p_dst = dxt_buf.data();
            if (!crnd::crnd_unpack_level(ctx, &p_dst, lvl_in, row_pitch, (crnd::uint32)m))
                break;

            size_t rgba_need = (size_t)mw * (size_t)mh * 4;
            if (rgba_buf.size() < rgba_need) rgba_buf.resize(rgba_need);
            decode_bc_level(inner_fmt, dxt_buf.data(), mw, mh, rgba_buf.data());
            dst_off += encode_etc2_level(target_fmt, rgba_buf.data(), mw, mh, dst + dst_off, pad_buf);
            actual_mips++;
            if (mw == 1 && mh == 1) break;
        }
        crnd::crnd_unpack_end(ctx);
    }
    else
    {
        if (src_fmt != 10 && src_fmt != 12 && src_fmt != 24 && src_fmt != 25) return -5;
        int bpb_in = (src_fmt == 10) ? 8 : 16;
        uint32_t src_off = 0;

        for (int m = 0; m < mip_count; m++)
        {
            int mw = std::max(1, width >> m);
            int mh = std::max(1, height >> m);
            int bx = (mw + 3) / 4;
            int by = (mh + 3) / 4;
            uint32_t lvl_in = (uint32_t)bx * (uint32_t)by * (uint32_t)bpb_in;
            uint32_t lvl_out = (uint32_t)bx * (uint32_t)by * bpb_out;
            if (src_off + lvl_in > src_len || dst_off + lvl_out > dst_cap) break;

            size_t rgba_need = (size_t)mw * (size_t)mh * 4;
            if (rgba_buf.size() < rgba_need) rgba_buf.resize(rgba_need);
            decode_bc_level(src_fmt, src + src_off, mw, mh, rgba_buf.data());
            dst_off += encode_etc2_level(target_fmt, rgba_buf.data(), mw, mh, dst + dst_off, pad_buf);
            src_off += lvl_in;
            actual_mips++;
            if (mw == 1 && mh == 1) break;
        }
    }

    if (actual_mips == 0) return -6;
    if (out_mip_count) *out_mip_count = actual_mips;
    return (int)dst_off;
}
