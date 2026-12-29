# 蓝图工坊 · 效果声明解析器

蓝图工坊 v2.0 支持用文本描述效果。这里公开声明语言的解析部分。输入一份文本，解析器返回属性、修饰器、事件及每个节点在源码中的位置。编辑器能据此直接标出重复声明的那一行。

## 试一份配置

需要 .NET 10 SDK。示例无第三方包依赖，请从仓库根目录运行。

```shell
dotnet run -- examples/breeze.effect
dotnet run -- --test
```

[微风示例](examples/breeze.effect)包含一个修饰器、两个前置条件和一个分支。输出如下

```text
/Demo/Breeze
properties 2, modifiers 1, events 1
on Enter at 7:5, conditions 2
```

再运行 `dotnet run -- examples/duplicate.effect`。这份文件特意把 `duration` 写了两遍。程序在第 3 行第 5 列给出 `JHX605`，退出码为 1。

## 读代码

- [EffectSource.cs](src/EffectSource.cs) 从词法分析走到带位置的声明树，支持数组、嵌套调用、条件合取和分支。数字使用不随系统区域变化的格式。
- [Diagnostics.cs](src/Diagnostics.cs) 保留诊断和异常类型。行列从 1 开始，列按 UTF-16 代码单元计数。
- [SyntaxChecks.cs](tests/SyntaxChecks.cs) 覆盖结构、换行符、重复属性、非法数值和嵌套深度。

示例中的路径、事件和函数名仅用于演示语法。解析器不执行声明，也不判断函数是否存在于游戏中。

## 同系列

[核心扩展系统](https://github.com/OpenJosiah/yijian-quest-extender-public)　/　[便利性扩展](https://github.com/OpenJosiah/yijian-convenience-extender-public)　/　[万象工坊](https://github.com/OpenJosiah/yijian-fx-studio-public)　/　[联机扩展](https://github.com/OpenJosiah/yijian-online-extender-public)

本仓库收录《逸剑风云决》非官方 Mod 工具链的部分源码。资产生成、字节码编译和作者工程未收录。可以离线运行示例和测试。未附开源许可证，其他用途请先联系作者。
