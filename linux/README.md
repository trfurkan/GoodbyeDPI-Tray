# GoodbyeDPI Tray — Linux

Windows uygulamasının aynısı: aynı pencere, tepsi simgesi ve ayarlar; altında Linux için yazılmış paket motoru, systemd hizmeti ve `gdpi` komutu. Deneme aşamasında.

## Arch Linux'ta kurulum

Hazır paketi (`goodbyedpi-tray-<sürüm>-x86_64.pkg.tar.zst`) indir, indirdiğin klasörde kur:

```bash
sudo pacman -U goodbyedpi-tray-*-x86_64.pkg.tar.zst
```

Kendin derlemek istersen:

```bash
cd linux/packaging
makepkg -si
```

Sonra menüden **GoodbyeDPI Tray**'i aç. Pencere, oturumu açık kullanıcıdan parola istemeden motoru yönetir.

Gerekenleri `pacman` kurar; kendin derlemek için `base-devel` ve `dotnet-sdk`. Kaldırmak için: `sudo pacman -R goodbyedpi-tray`.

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
| `gdpi help` | Bütün komutlar |

Profiller, DNS sunucuları ve site listesi Windows uygulamasıyla aynıdır.

## Nasıl çalışır?

nftables, 80 ve 443'e giden bağlantıların ilk paketlerini motora verir. Motor isteği birleştirir, site listedeyse önce siteye ulaşmayan sahte bir istek, sonra gerçek isteği parçalar hâlinde gönderir. Listede olmayan siteler olduğu gibi geçer. DNS sorguları operatörün araya girmediği bir porta yönlendirilir; sistemin DNS dosyasına dokunulmaz. Hizmet durunca bütün kurallar silinir.

Motor, kalıcı bir hesap kullanmadan yalnızca ağ yetkileriyle çalışır ve site adlarını kaydetmez.

## Pencere

`ui/`, Windows kaynaklarını (`src/`) olduğu gibi derler. `Drawing.cs`, `Controls.cs`, `Panels.cs` ve `Window.cs` Windows Forms'un kullanılan kısmını Avalonia üzerinde sağlar; `Platform.cs` hizmet, ayar ve bildirimlerin Linux karşılığıdır. Linux'ta farklı olan birkaç satır `adapt.txt` içindedir; Windows tarafında o satırlar değişirse derleme durur.

## Hazır paketi üretmek

`python3 linux/packaging/make-package.py`, paketi `dist/` içine koyar. Arch gerekmez: gcc, make ve Python 3.14 yeter; pencere önceden derlenmiş olmalıdır (`make -C linux ui`).

## Test

`make -C linux test` (root gerekmez; nftables kuralları yalnızca root ile denetlenir).

Yöntem [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI)'dan (ValdikSS, Apache 2.0) alınmıştır.
