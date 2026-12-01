#include <stdint.h>
#include <stddef.h>
#include <string.h>
#include <vector>
#include <algorithm>

#define BCDEC_STATIC
#define BCDEC_IMPLEMENTATION
#include "bcdec.h"
#include "crn_decomp.h"

static void decode_bc_level(int fmt, const uint8_t* src, int w, int h, uint8_t* dst)
{
    int bx = (w + 3) / 4;
    int by = (h + 3) / 4;
    int bpb = (fmt == 10) ? 8 : 16;
    const uint8_t* p = src;
    uint8_t tmp[64];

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
        if (!crnd::crnd_get_texture_info(src, src_len, &ti)) return -2;

        int inner_fmt = (ti.m_format == cCRNFmtDXT1) ? 10 : 12;
        int bpb = (inner_fmt == 10) ? 8 : 16;
        int levels = std::min(mip_count, (int)ti.m_levels);
        if (levels < 1) levels = 1;

        crnd::crnd_unpack_context ctx = crnd::crnd_unpack_begin(src, src_len);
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

    if (fmt != 10 && fmt != 12 && fmt != 25) return -5;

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
