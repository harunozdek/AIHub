"use client";

import { useEffect, useRef, useState } from "react";
import type { IssuedLogSourceKey } from "@/lib/api-client";

/**
 * Bir kez gösterilen anahtar (Spec 0017, R-2, AC-2, AC-5). Anahtar salt okunur bir alandadır ve her durumda seçilebilir;
 * "Kopyala" panoya yazar, sonucu duyurulur: "Kopyalandı" ya da pano erişimi yoksa elle kopyalama yolu (E-5). Kapatırken
 * ek onay sorulmaz (E-4); kapatılan anahtar geri getirilemez. Anahtar yalnızca bu bileşenin prop'undadır.
 */
export function AnahtarGosterimi({ issued, onKapat }: { issued: IssuedLogSourceKey; onKapat: () => void }) {
  const alanRef = useRef<HTMLInputElement>(null);
  const [kopya, setKopya] = useState<"" | "tamam" | "hata">("");
  // Aynı sonuç ikinci kez de duyurulsun diye mesaj her denemede yeniden kurulur.
  const [deneme, setDeneme] = useState(0);

  // Pencere ekleme ya da onay görünümünden geçince odak anahtar alanına gider (Accessibility).
  useEffect(() => {
    alanRef.current?.focus();
    alanRef.current?.select();
  }, []);

  async function kopyala() {
    setDeneme((n) => n + 1);
    try {
      await navigator.clipboard.writeText(issued.apiKey);
      setKopya("tamam");
    } catch {
      setKopya("hata");
      alanRef.current?.focus();
      alanRef.current?.select();
    }
  }

  return (
    <div className="grid gap-4">
      <p className="break-words">
        <span className="font-mono font-semibold">{issued.serviceName}</span> için API anahtarı:
      </p>
      <div className="min-w-0">
        <label htmlFor="anahtar-degeri" className="block text-sm font-medium">API anahtarı</label>
        <div className="mt-1 flex gap-2">
          <input
            ref={alanRef}
            id="anahtar-degeri"
            type="text"
            readOnly
            value={issued.apiKey}
            autoComplete="off"
            spellCheck={false}
            onFocus={(e) => e.currentTarget.select()}
            aria-describedby="anahtar-uyari"
            className="min-w-0 flex-1 rounded border border-zinc-400 bg-zinc-50 px-2 py-1.5 font-mono text-sm dark:border-zinc-600 dark:bg-zinc-950"
          />
          <button type="button" onClick={kopyala} className="shrink-0 rounded border border-zinc-300 px-3 py-1.5 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800">
            Kopyala
          </button>
        </div>
      </div>
      <p id="anahtar-uyari" className="rounded border border-amber-300 bg-amber-50 p-2 text-sm text-amber-900 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-100">
        Bu anahtar bir daha gösterilmez. Şimdi kopyalayıp uygulamanıza girin.
      </p>
      <div aria-live="polite" className="text-sm">
        {kopya === "tamam" && <p key={deneme} className="text-green-800 dark:text-green-300">Kopyalandı</p>}
        {kopya === "hata" && <p key={deneme} className="text-red-700 dark:text-red-300">Kopyalanamadı, anahtarı seçip elle kopyalayın.</p>}
      </div>
      <div className="flex justify-end">
        <button type="button" onClick={onKapat} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800">
          Kapat
        </button>
      </div>
    </div>
  );
}
