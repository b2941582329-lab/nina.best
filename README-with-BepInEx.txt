妮娜的日常清扫 v1.9.172（带 BepInEx 版）
====================================

这个包包含：
- BepInEx 6.0.0-be.785 本体
- .NET 6 运行时（dotnet 文件夹）
- 当前游戏版本生成的 BepInEx/interop
- AbyssSL 1.9.172 插件
- 妮娜桌宠 NinaPet

安装：
1. 先备份游戏目录和已有 BepInEx/plugins；
2. 把本压缩包里的 winhttp.dll、doorstop_config.ini、.doorstop_version、dotnet 文件夹和 BepInEx 文件夹放到游戏根目录（与游戏 exe 同级）；
3. 启动游戏。

注意：
- dotnet 文件夹必须和 winhttp.dll、BepInEx 同级，否则 Doorstop 找不到 dotnet\coreclr.dll，BepInEx 不会加载；
- BepInEx/interop 与当前游戏版本绑定；游戏更新后可能需要重新生成 interop；
- 本包不包含其他 BepInEx 插件（如翻译 Mod），不会覆盖原有 BepInEx 插件目录下的其他插件；
- 升级时请保留自己已有的 BepInEx/plugins/AbyssSL/config.json 和掉落统计文件，不要用包内的默认 config.json 覆盖；
- BepInEx 使用 LGPL-2.1，许可文本在 BepInEx/LICENSE-BepInEx.txt；
- 素材版权归原权利人，详见 README/NOTICE。
