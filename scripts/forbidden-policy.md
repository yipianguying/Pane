# fork 打包政策

公开副本不携带上游内部政策。本仓库打包时通过 `-PolicyPath scripts/forbidden-policy.md` 显式提供扫描规则，
用于防止本机环境信息（绝对路径、用户目录）被打进安装包。

```forbidden
E:[\\/]+JavaProject
[A-Z]:[\\/]+Users[\\/]+[A-Za-z0-9_.-]+
```
