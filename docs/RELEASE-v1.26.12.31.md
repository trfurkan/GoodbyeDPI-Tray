**Güvenlik**

- Program Files dışına yapılan kurulumlarda bir güvenlik açığı kapatıldı: Bilgisayardaki yönetici olmayan bir kullanıcı, kurulum klasörünü değiştirerek yönetici hakları elde edebiliyordu. Kurucu artık böyle klasörlere kurulum yapmıyor. Uygulama zaten böyle bir yerde kuruluysa güncellerken uyarıyor; o durumda kaldırıp Program Files'a yeniden kurmanı öneririz. Program Files'a kurduysan bu açık seni etkilemiyor.

**Düzeltmeler**

- Mola sırasında site listesini ya da grupları değiştirmek artık molayı bitirmiyor; biten mola da ekranda kalmıyor.
- Uygulama yeni açılırken verilen başlat ve durdur komutları kaybolmuyor.
- Erişim testi, proxy'nin reddettiği siteleri "erişilebilir" göstermiyor.
- Site listesinde adres ekleme ve arama düzeltildi. Eklemek istediğin site kapalı bir gruptaysa hangi grubu açman gerektiği yazıyor.
- Yarıda kalan kurulum, önceki hâline daha güvenilir biçimde dönüyor.

**İyileştirmeler**

- Windows ekran ölçeği %100'ün üstündeyken pencereler ve menüler artık bulanık değil, net görünüyor.
- Eksik İngilizce ve Rusça çeviriler tamamlandı.
- 32 bit Windows için ayrı bir kurucu eklendi: GoodbyeDPI-32bit-Installer. Ana kurucu 32 bit Windows'ta da çalışmaya devam ediyor.
