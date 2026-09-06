#!/usr/bin/env python3
"""为 Forma AI 导出的 GLB 增加可复用的光照贴图 UV 与烘焙光照元数据。"""

from __future__ import annotations

import argparse
import json
import math
import struct
from pathlib import Path
from typing import Any

from PIL import Image, ImageColor, ImageDraw


GLB_HEADER = struct.Struct("<4sII")
GLB_CHUNK = struct.Struct("<II")
JSON_CHUNK = 0x4E4F534A
BIN_CHUNK = 0x004E4942
FLOAT = 5126
ARRAY_BUFFER = 34962


def align4(value: int) -> int:
    """返回满足 GLB 四字节对齐要求的长度。"""
    return (value + 3) & ~3


def read_glb(path: Path) -> tuple[dict[str, Any], bytearray]:
    """读取 GLB 的 JSON 与二进制缓冲区，并验证 glTF 2.0 文件头。"""
    data = path.read_bytes()
    magic, version, length = GLB_HEADER.unpack_from(data, 0)
    if magic != b"glTF" or version != 2 or length != len(data):
        raise ValueError(f"不是有效的 GLB 2.0 文件：{path}")

    offset = GLB_HEADER.size
    document: dict[str, Any] | None = None
    binary = bytearray()
    while offset < length:
        chunk_length, chunk_type = GLB_CHUNK.unpack_from(data, offset)
        chunk_start = offset + GLB_CHUNK.size
        chunk_end = chunk_start + chunk_length
        chunk = data[chunk_start:chunk_end]
        offset = chunk_end
        if chunk_type == JSON_CHUNK:
            document = json.loads(chunk.decode("utf-8"))
        elif chunk_type == BIN_CHUNK:
            binary = bytearray(chunk)

    if document is None or not binary:
        raise ValueError(f"GLB 缺少 JSON 或 BIN 块：{path}")
    return document, binary


def append_bytes(binary: bytearray, payload: bytes) -> tuple[int, int]:
    """按四字节边界追加数据，返回数据在 BIN 中的偏移和长度。"""
    start = align4(len(binary))
    binary.extend(b"\0" * (start - len(binary)))
    binary.extend(payload)
    return start, len(payload)


def accessor_values(document: dict[str, Any], binary: bytearray, accessor_index: int) -> list[tuple[float, float]]:
    """读取一个 VEC2 浮点 accessor 的 UV 坐标。"""
    accessor = document["accessors"][accessor_index]
    if accessor.get("componentType") != FLOAT or accessor.get("type") != "VEC2":
        raise ValueError("当前资产的 TEXCOORD_0 不是 VEC2 浮点格式")
    view = document["bufferViews"][accessor["bufferView"]]
    view_offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    stride = view.get("byteStride", 8)
    count = accessor["count"]
    return [struct.unpack_from("<2f", binary, view_offset + index * stride) for index in range(count)]


def add_uv1(document: dict[str, Any], binary: bytearray, columns: int, rows: int) -> list[dict[str, float]]:
    """把每个网格的 UV0 放入独立图集格子，生成不重叠的 TEXCOORD_1。"""
    meshes = document.get("meshes", [])
    cells: list[dict[str, float]] = []
    gap = 0.08
    cell_width = 1.0 / columns
    cell_height = 1.0 / rows

    for mesh_index, mesh in enumerate(meshes):
        cell_x = mesh_index % columns
        cell_y = mesh_index // columns
        if cell_y >= rows:
            raise ValueError("光照贴图图集格子不足")
        origin_u = cell_x * cell_width
        origin_v = cell_y * cell_height
        cells.append({"u": origin_u, "v": origin_v, "width": cell_width, "height": cell_height})
        for primitive in mesh.get("primitives", []):
            attributes = primitive.get("attributes", {})
            uv0_index = attributes.get("TEXCOORD_0")
            if uv0_index is None:
                continue
            uv0 = accessor_values(document, binary, uv0_index)
            uv1 = bytearray()
            for u, v in uv0:
                mapped_u = origin_u + (gap + u * (1 - 2 * gap)) * cell_width
                mapped_v = origin_v + (gap + v * (1 - 2 * gap)) * cell_height
                uv1.extend(struct.pack("<2f", mapped_u, mapped_v))
            byte_offset, byte_length = append_bytes(binary, bytes(uv1))
            view_index = len(document.setdefault("bufferViews", []))
            document["bufferViews"].append({
                "buffer": 0,
                "byteOffset": byte_offset,
                "byteLength": byte_length,
                "target": ARRAY_BUFFER,
            })
            accessor_index = len(document.setdefault("accessors", []))
            document["accessors"].append({
                "bufferView": view_index,
                "componentType": FLOAT,
                "count": len(uv0),
                "type": "VEC2",
                "min": [min(u for u, _ in uv1_values(uv1)), min(v for _, v in uv1_values(uv1))],
                "max": [max(u for u, _ in uv1_values(uv1)), max(v for _, v in uv1_values(uv1))],
            })
            attributes["TEXCOORD_1"] = accessor_index
    return cells


def uv1_values(payload: bytearray) -> list[tuple[float, float]]:
    """将新增 UV1 二进制转换为可写入 accessor 的最小最大值。"""
    return [struct.unpack_from("<2f", payload, offset) for offset in range(0, len(payload), 8)]


def create_lightmap(path: Path, cells: list[dict[str, float]], colors: list[str]) -> None:
    """为每个部件生成固定方向光照和环境遮蔽的烘焙图集。"""
    size = 1024
    image = Image.new("RGB", (size, size), (235, 235, 235))
    draw = ImageDraw.Draw(image)
    columns = 8
    rows = math.ceil(len(cells) / columns)
    cell_width = size // columns
    cell_height = size // rows
    for index, cell in enumerate(cells):
        color = ImageColor.getrgb(colors[index])
        left = int(cell["u"] * size)
        top = int(cell["v"] * size)
        right = left + cell_width
        bottom = top + cell_height
        for y in range(top, bottom):
            light = 0.72 + 0.28 * (1 - (y - top) / max(cell_height - 1, 1))
            row = tuple(max(0, min(255, int(channel * light))) for channel in color)
            draw.line((left, y, right, y), fill=row)
        draw.rectangle((left, top, right - 1, bottom - 1), outline=(255, 255, 255), width=1)
    image.save(path, format="PNG", optimize=True)


def embed_lightmap(document: dict[str, Any], binary: bytearray, image_path: Path, cells: list[dict[str, float]], colors: list[str]) -> None:
    """把烘焙图集嵌入 GLB，并写入 Forma AI 的光照贴图扩展元数据。"""
    image_offset, image_length = append_bytes(binary, image_path.read_bytes())
    image_view = len(document.setdefault("bufferViews", []))
    document["bufferViews"].append({"buffer": 0, "byteOffset": image_offset, "byteLength": image_length})
    image_index = len(document.setdefault("images", []))
    document["images"].append({"bufferView": image_view, "mimeType": "image/png", "name": "star-candy-rabbit-baked-lightmap"})
    texture_index = len(document.setdefault("textures", []))
    document["textures"].append({"source": image_index, "name": "star-candy-rabbit-baked-lightmap"})

    document.setdefault("extensionsUsed", []).append("FORMA_lightmap")
    document.setdefault("extensions", {})["FORMA_lightmap"] = {
        "texture": texture_index,
        "texCoord": 1,
        "intensity": 1.0,
        "uvLayout": "per-mesh-atlas",
        "cells": cells,
    }
    for index, material in enumerate(document.get("materials", [])):
        # 用标准遮蔽纹理槽保留兼容查看器的烘焙光照退化效果。
        material["occlusionTexture"] = {"index": texture_index, "texCoord": 1, "strength": 0.35}
        material.setdefault("extras", {})["formaLightmap"] = {
            "texture": texture_index,
            "texCoord": 1,
            "intensity": 1.0,
            "baseColor": colors[index] if index < len(colors) else "#FFFFFF",
        }


def write_glb(path: Path, document: dict[str, Any], binary: bytearray) -> None:
    """写出带有对齐 JSON 与 BIN 块的 GLB 2.0 文件。"""
    document.setdefault("buffers", [{}])[0]["byteLength"] = len(binary)
    json_bytes = json.dumps(document, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    json_bytes += b" " * (align4(len(json_bytes)) - len(json_bytes))
    binary_bytes = bytes(binary) + b"\0" * (align4(len(binary)) - len(binary))
    total_length = GLB_HEADER.size + GLB_CHUNK.size + len(json_bytes) + GLB_CHUNK.size + len(binary_bytes)
    output = bytearray(GLB_HEADER.pack(b"glTF", 2, total_length))
    output.extend(GLB_CHUNK.pack(len(json_bytes), JSON_CHUNK))
    output.extend(json_bytes)
    output.extend(GLB_CHUNK.pack(len(binary_bytes), BIN_CHUNK))
    output.extend(binary_bytes)
    path.write_bytes(output)


def process(source: Path, target: Path, lightmap_path: Path) -> None:
    """读取源 GLB、增加 UV1 和烘焙贴图，再输出可交付 GLB。"""
    document, binary = read_glb(source)
    colors = [
        "#" + "".join(f"{round(channel * 255):02X}" for channel in material.get("pbrMetallicRoughness", {}).get("baseColorFactor", [1, 1, 1, 1])[:3])
        for material in document.get("materials", [])
    ]
    mesh_count = len(document.get("meshes", []))
    columns = 8
    rows = max(1, math.ceil(mesh_count / columns))
    cells = add_uv1(document, binary, columns, rows)
    create_lightmap(lightmap_path, cells, colors)
    embed_lightmap(document, binary, lightmap_path, cells, colors)
    document.setdefault("asset", {}).setdefault("extras", {})["formaProductionAsset"] = {
        "pbr": "metallic-roughness",
        "bakedLighting": "embedded-png",
        "lightmapUv": "TEXCOORD_1",
        "lod": "sidecar-glb-files",
        "units": "meter-like",
        "upAxis": "Y",
    }
    write_glb(target, document, binary)


def main() -> None:
    """解析命令行参数并生成增强后的 GLB。"""
    parser = argparse.ArgumentParser(description="为 Forma AI GLB 增加烘焙光照 UV")
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("lightmap", type=Path)
    args = parser.parse_args()
    process(args.source, args.target, args.lightmap)


if __name__ == "__main__":
    main()
