"use client";

import { useState } from "react";
import type { PermissionInfo } from "@/lib/api-client";

/**
 * Ekran başına Görüntüle/Yönet onay kutuları (Spec 0023, User experience 2, Accessibility). Her ekran bir grup olarak
 * duyurulur; kutular "Ekran: Görüntüle" / "Ekran: Yönet" adıyla etiketlidir. Yönet işaretliyken aynı ekranın Görüntüle
 * kutusu işaretli ve devre dışıdır (Yönet, Görüntüle'yi kapsar; 0022 R-1); Yönet kaldırılınca Görüntüle işaretli kalır.
 * Devre dışı kutu gönderilmediği için kodu gizli alanla gönderilir.
 */
export function YetkiSecimi({ yetkiler, secili, hata }: { yetkiler: PermissionInfo[]; secili: string[]; hata?: string }) {
  const [isaretli, setIsaretli] = useState(() => new Set(secili));
  const ekranlar = [...new Set(yetkiler.map((y) => y.screen))];

  function degistir(kod: string, deger: boolean, birlikte?: string) {
    setIsaretli((onceki) => {
      const yeni = new Set(onceki);
      if (deger) {
        yeni.add(kod);
        if (birlikte) yeni.add(birlikte);
      } else {
        yeni.delete(kod);
      }
      return yeni;
    });
  }

  return (
    <fieldset className="grid gap-3" aria-describedby={hata ? "rol-yetkiler-hata" : undefined}>
      <legend className="mb-1 text-sm font-medium">Yetkiler</legend>
      {ekranlar.map((ekran) => {
        const gorunum = yetkiler.find((y) => y.screen === ekran && y.kind === "view");
        const yonetim = yetkiler.find((y) => y.screen === ekran && y.kind === "manage");
        const yonetimVar = yonetim ? isaretli.has(yonetim.code) : false;
        return (
          <fieldset key={ekran} className="min-w-0">
            <legend className="text-sm break-words">{ekran}</legend>
            <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
              {gorunum && (
                <label className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    name="permissions"
                    value={gorunum.code}
                    checked={yonetimVar || isaretli.has(gorunum.code)}
                    disabled={yonetimVar}
                    onChange={(e) => degistir(gorunum.code, e.target.checked)}
                    aria-label={`${ekran}: Görüntüle`}
                  />
                  Görüntüle
                </label>
              )}
              {gorunum && yonetimVar && <input type="hidden" name="permissions" value={gorunum.code} />}
              {yonetim && (
                <label className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    name="permissions"
                    value={yonetim.code}
                    checked={yonetimVar}
                    onChange={(e) => degistir(yonetim.code, e.target.checked, gorunum?.code)}
                    aria-label={`${ekran}: Yönet`}
                  />
                  Yönet
                </label>
              )}
            </div>
          </fieldset>
        );
      })}
      {hata && <p id="rol-yetkiler-hata" className="text-sm text-red-700 dark:text-red-300">{hata}</p>}
    </fieldset>
  );
}
