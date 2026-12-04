# AllyDeck 签名证书（公开部分）

`AllyDeck.cer` 是 AllyDeck MSIX 包使用的**固定自签名代码签名证书**的公开部分（Subject: `CN=AllyDeck Dev`，有效期至 2031-12-03，SHA1 指纹 `F388AEC46C551E952C035713686D6A841455DDA5`）。

- 私钥（PFX）和密码只存放在 GitHub Secrets：`ALLYDECK_SIGNING_PFX_BASE64`、`ALLYDECK_SIGNING_PFX_PASSWORD`，CI 打包时读取。
- 在 Ally X 上**只需导入一次**：双击 `AllyDeck.cer` → 安装证书 → 本地计算机 → 将所有的证书都放入下列存储 → 受信任的人。
- MSIX 清单里的 `Publisher` 必须与证书 Subject 完全一致：`CN=AllyDeck Dev`。
