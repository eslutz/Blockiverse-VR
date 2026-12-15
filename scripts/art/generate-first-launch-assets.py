#!/usr/bin/env python3
"""Maintain Android branding and missing import metadata for the authored artwork."""

import os
import zlib


ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BRANDING_DIR = "Assets/Blockiverse/Art/Sprites/Branding"
APP_ICON_PATH = f"{BRANDING_DIR}/blockiverse_app_icon.png"
LAUNCH_ART_PATH = f"{BRANDING_DIR}/blockiverse_launch_landscape.png"
SPLASH_PATH = f"{BRANDING_DIR}/blockiverse_launch_landscape_named.png"
ANDROID_LIBRARY_DIR = "Assets/Plugins/Android/BlockiverseBranding.androidlib"
ANDROID_MANIFEST_PATH = f"{ANDROID_LIBRARY_DIR}/AndroidManifest.xml"
ANDROID_GRADLE_PATH = f"{ANDROID_LIBRARY_DIR}/build.gradle"
ANDROID_RES_DIR = f"{ANDROID_LIBRARY_DIR}/res"
ANDROID_VALUES_DIR = f"{ANDROID_RES_DIR}/values"
ANDROID_STRINGS_PATH = f"{ANDROID_VALUES_DIR}/strings.xml"

META_GUIDS = {
    BRANDING_DIR: "c226a9d3f04c4f458a81934051013f9e",
    APP_ICON_PATH: "a7184a73e67f4e688ee627ea6a34c6d9",
    LAUNCH_ART_PATH: "6e4cf5e26f6546f0b967f7ea13af3f7c",
    SPLASH_PATH: "0632e70e945440ac8ef06e8c5ed73414",
    ANDROID_LIBRARY_DIR: "c09d8e7d2cbb4fb79f22b6f2dd0a2752",
    ANDROID_MANIFEST_PATH: "897410b6efad4bb68d8c70a42704d399",
    ANDROID_GRADLE_PATH: "0ce7101eaa524377b56ea116feebc54a",
    ANDROID_RES_DIR: "2905a0a08949423d92ad23a5fe19d03c",
    ANDROID_VALUES_DIR: "b07d2e72e62142c1a7c5905d7dba0c2d",
    ANDROID_STRINGS_PATH: "3a7b6efc472c4d61b7fb685e03cf7894",
}


def guid_for(path):
    if path not in META_GUIDS:
        META_GUIDS[path] = f"{zlib.crc32(path.encode('utf-8')) & 0xFFFFFFFF:08x}" * 4
    return META_GUIDS[path][:32]


def write_folder_meta(relative_path):
    path = os.path.join(ROOT, f"{relative_path}.meta")

    if os.path.exists(path):
        return

    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "fileFormatVersion: 2\n"
            f"guid: {guid_for(relative_path)}\n"
            "folderAsset: yes\n"
            "DefaultImporter:\n"
            "  externalObjects: {}\n"
            "  userData:\n"
            "  assetBundleName:\n"
            "  assetBundleVariant:\n"
        )


def write_default_meta(relative_path):
    with open(os.path.join(ROOT, f"{relative_path}.meta"), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "fileFormatVersion: 2\n"
            f"guid: {guid_for(relative_path)}\n"
            "DefaultImporter:\n"
            "  externalObjects: {}\n"
            "  userData:\n"
            "  assetBundleName:\n"
            "  assetBundleVariant:\n"
        )


def write_texture_meta(relative_path, max_size, sprite=False):
    texture_type = 8 if sprite else 0
    sprite_mode = 1 if sprite else 0
    pixels_per_unit = 100 if not sprite else 100

    with open(os.path.join(ROOT, f"{relative_path}.meta"), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "fileFormatVersion: 2\n"
            f"guid: {guid_for(relative_path)}\n"
            "TextureImporter:\n"
            "  internalIDToNameTable: []\n"
            "  externalObjects: {}\n"
            "  serializedVersion: 13\n"
            "  mipmaps:\n"
            "    mipMapMode: 0\n"
            "    enableMipMap: 0\n"
            "    sRGBTexture: 1\n"
            "    linearTexture: 0\n"
            "    fadeOut: 0\n"
            "    borderMipMap: 0\n"
            "    mipMapsPreserveCoverage: 0\n"
            "    alphaTestReferenceValue: 0.5\n"
            "    mipMapFadeDistanceStart: 1\n"
            "    mipMapFadeDistanceEnd: 3\n"
            "  bumpmap:\n"
            "    convertToNormalMap: 0\n"
            "    externalNormalMap: 0\n"
            "    heightScale: 0.25\n"
            "    normalMapFilter: 0\n"
            "  isReadable: 0\n"
            "  streamingMipmaps: 0\n"
            "  streamingMipmapsPriority: 0\n"
            "  vTOnly: 0\n"
            "  ignoreMipmapLimit: 0\n"
            "  grayScaleToAlpha: 0\n"
            "  generateCubemap: 6\n"
            "  cubemapConvolution: 0\n"
            "  seamlessCubemap: 0\n"
            "  textureFormat: 1\n"
            f"  maxTextureSize: {max_size}\n"
            "  textureSettings:\n"
            "    serializedVersion: 2\n"
            "    filterMode: 0\n"
            "    aniso: 1\n"
            "    mipBias: 0\n"
            "    wrapU: 1\n"
            "    wrapV: 1\n"
            "    wrapW: 1\n"
            "  nPOTScale: 0\n"
            "  lightmap: 0\n"
            "  compressionQuality: 50\n"
            f"  spriteMode: {sprite_mode}\n"
            "  spriteExtrude: 1\n"
            "  spriteMeshType: 1\n"
            "  alignment: 0\n"
            "  spritePivot: {x: 0.5, y: 0.5}\n"
            f"  spritePixelsToUnits: {pixels_per_unit}\n"
            "  spriteBorder: {x: 0, y: 0, z: 0, w: 0}\n"
            "  spriteGenerateFallbackPhysicsShape: 1\n"
            "  alphaUsage: 1\n"
            "  alphaIsTransparency: 0\n"
            "  spriteTessellationDetail: -1\n"
            f"  textureType: {texture_type}\n"
            "  textureShape: 1\n"
            "  singleChannelComponent: 0\n"
            "  flipbookRows: 1\n"
            "  flipbookColumns: 1\n"
            "  maxTextureSizeSet: 0\n"
            "  compressionQualitySet: 0\n"
            "  textureFormatSet: 0\n"
            "  ignorePngGamma: 0\n"
            "  applyGammaDecoding: 0\n"
            "  swizzle: 50462976\n"
            "  cookieLightType: 0\n"
            "  platformSettings:\n"
            "  - serializedVersion: 3\n"
            "    buildTarget: DefaultTexturePlatform\n"
            f"    maxTextureSize: {max_size}\n"
            "    resizeAlgorithm: 0\n"
            "    textureFormat: -1\n"
            "    textureCompression: 0\n"
            "    compressionQuality: 50\n"
            "    crunchedCompression: 0\n"
            "    allowsAlphaSplitting: 0\n"
            "    overridden: 0\n"
            "    androidETC2FallbackOverride: 0\n"
            "    forceMaximumCompressionQuality_BC6H_BC7: 0\n"
            "  - serializedVersion: 3\n"
            "    buildTarget: Android\n"
            f"    maxTextureSize: {max_size}\n"
            "    resizeAlgorithm: 0\n"
            "    textureFormat: -1\n"
            "    textureCompression: 0\n"
            "    compressionQuality: 50\n"
            "    crunchedCompression: 0\n"
            "    allowsAlphaSplitting: 0\n"
            "    overridden: 1\n"
            "    androidETC2FallbackOverride: 0\n"
            "    forceMaximumCompressionQuality_BC6H_BC7: 0\n"
            "  spriteSheet:\n"
            "    serializedVersion: 2\n"
            "    sprites: []\n"
            "    outline: []\n"
            "    physicsShape: []\n"
            "    bones: []\n"
            "    spriteID: 5e97eb03825dee720800000000000000\n"
            "    internalID: 0\n"
            "    vertices: []\n"
            "    indices:\n"
            "    edges: []\n"
            "    weights:\n"
            "    secondaryTextures: []\n"
            "    nameFileIdTable: {}\n"
            "  mipmapLimitGroupName:\n"
            "  pSDRemoveMatte: 0\n"
            "  userData:\n"
            "  assetBundleName:\n"
            "  assetBundleVariant:\n"
        )


def write_assets():
    # The authored PNGs and their GUIDs are referenced by Player Settings and
    # the OpenXR splash. A missing LFS object must never turn into placeholder art.
    textures = ((APP_ICON_PATH, 512), (LAUNCH_ART_PATH, 2048), (SPLASH_PATH, 2048))
    for texture, _ in textures:
        with open(os.path.join(ROOT, texture), "rb") as artwork:
            if artwork.read(8) != b"\x89PNG\r\n\x1a\n":
                raise ValueError(f"Expected the tracked PNG at {texture}. Check Git LFS.")

    folders = [
        BRANDING_DIR,
        ANDROID_LIBRARY_DIR,
        ANDROID_RES_DIR,
        ANDROID_VALUES_DIR,
    ]

    for folder in folders:
        os.makedirs(os.path.join(ROOT, folder), exist_ok=True)
        write_folder_meta(folder)

    for texture, size in textures:
        if not os.path.exists(os.path.join(ROOT, texture + ".meta")):
            write_texture_meta(texture, size, sprite=False)

    with open(os.path.join(ROOT, ANDROID_MANIFEST_PATH), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
            "<manifest>\n"
            "    <application />\n"
            "</manifest>\n"
        )

    write_default_meta(ANDROID_MANIFEST_PATH)

    with open(os.path.join(ROOT, ANDROID_GRADLE_PATH), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "apply plugin: 'com.android.library'\n\n"
            "dependencies {\n"
            "    implementation fileTree(dir: 'bin', include: ['*.jar'])\n"
            "    implementation fileTree(dir: 'libs', include: ['*.jar'])\n"
            "}\n\n"
            "android {\n"
            "    namespace 'dev.ericslutz.blockiversevr.branding'\n"
            "    compileSdk 34\n"
            "    buildToolsVersion = '36.0.0'\n\n"
            "    defaultConfig {\n"
            "        minSdk 32\n"
            "        targetSdk 34\n"
            "    }\n\n"
            "    lint {\n"
            "        abortOnError false\n"
            "    }\n\n"
            "    sourceSets {\n"
            "        main {\n"
            "            manifest.srcFile 'AndroidManifest.xml'\n"
            "            res.srcDirs = ['res']\n"
            "            assets.srcDirs = ['assets']\n"
            "            jniLibs.srcDirs = ['libs']\n"
            "        }\n"
            "    }\n"
            "}\n"
        )

    write_default_meta(ANDROID_GRADLE_PATH)

    with open(os.path.join(ROOT, ANDROID_STRINGS_PATH), "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
            "<resources>\n"
            "    <string name=\"app_name\">Blockiverse</string>\n"
            "    <string name=\"game_view_content_description\">Blockiverse</string>\n"
            "</resources>\n"
        )

    write_default_meta(ANDROID_STRINGS_PATH)


if __name__ == "__main__":
    write_assets()
