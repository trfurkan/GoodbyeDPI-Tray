# GoodbyeDPI Tray — Linux

Windows uygulamasının aynısı: aynı pencere, tepsi simgesi ve ayarlar; altında Linux için yazılmış paket motoru, systemd hizmeti ve `gdpi` komutu. Deneme aşamasında.

## Arch Linux'ta kurulum

```bash
cd linux/packaging
makepkg -si
```

Sonra menüden **GoodbyeDPI Tray**'i aç. Pencere, oturumu açık kullanıcıdan parola istemeden motoru yönetir.

Gerekenleri `makepkg` kurar; derlemek için `base-devel` ve `dotnet-sdk`. Kaldırmak için: `sudo pacman -R goodbyedpi-tray`.

## Komutlar

| Komut | Ne yapar? |
| --- | --- |
| `gdpi` | Durumu gösterir |
| `gdpi start` / `stop` | Başlatır, durdurur |
| `gdpi pause 5` / `15` | 5 ya da 15 dakika mola verir |
| `gdpi find` | Bağlantına uyan profili bulur |
| `gdpi sites blocked` / `all` | Yalnızca engelli siteler ya da tüm siteler |
| `gdpi sites add site.com` | Listeye site ekler |
| `gdpi autostart on` | Bilgisayar açılınca başlar |
| `gdpi phone on` | Telefonun da Tailscale üzerinden yararlanır |
| `gdpi help` | Bütün komutlar |

Profiller, DNS sunucuları ve site listesi Windows uygulamasıyla aynıdır.

## Nasıl çalışır?

nftables, 80 ve 443'e giden bağlantıların ilk paketlerini motora verir. Motor isteği birleştirir, site listedeyse önce siteye ulaşmayan sahte bir istek, sonra gerçek isteği parçalar hâlinde gönderir. Listede olmayan siteler olduğu gibi geçer. DNS sorguları operatörün araya girmediği bir porta yönlendirilir; sistemin DNS dosyasına dokunulmaz. Hizmet durunca bütün kurallar silinir.

Motor, kalıcı bir hesap kullanmadan yalnızca ağ yetkileriyle çalışır ve site adlarını kaydetmez.

## Telefonunda da kullanmak

Tepsi menüsündeki **Telefonunda da kullan** ya da `gdpi phone on`, motoru yalnızca senin Tailscale cihazların için de açar. Ardından bu bilgisayarda `sudo tailscale set --advertise-exit-node` çalıştır, [Tailscale yönetim sayfasında](https://login.tailscale.com/admin/machines) bu bilgisayar için **Edit exit node > Use as exit node** seç, telefonda **Exit node** olarak bu bilgisayarı seç. Modemde port açma.

## Pencere

`ui/`, Windows kaynaklarını (`src/`) olduğu gibi derler. `Drawing.cs`, `Controls.cs`, `Panels.cs` ve `Window.cs` Windows Forms'un kullanılan kısmını Avalonia üzerinde sağlar; `Platform.cs` hizmet, ayar ve bildirimlerin Linux karşılığıdır. Linux'ta farklı olan birkaç satır `adapt.txt` içindedir; Windows tarafında o satırlar değişirse derleme durur.

## Test

`make -C linux test` (root gerekmez; nftables kuralları yalnızca root ile denetlenir).

Yöntem [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI)'dan (ValdikSS, Apache 2.0) alınmıştır.
