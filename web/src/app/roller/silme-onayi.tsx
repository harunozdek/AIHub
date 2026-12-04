"use client";

import { useActionState, useEffect, useEffectEvent } from "react";
import type { RoleRow } from "@/lib/api-client";
import { rolSilAction, type RolSilState } from "./actions";

const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";

/**
 * Rol silme onayı (Spec 0023, R-3, States). Kullanıcısı olan rol ve genel hata pencerede gösterilir; pencere açık kalır,
 * rol değişmez. İşlem sürerken düğmeler devre dışıdır.
 */
export function SilmeOnayi({
  rol,
  onBitti,
  onVazgec,
  onIsleniyor,
}: {
  rol: RoleRow;
  onBitti: () => void;
  onVazgec: () => void;
  onIsleniyor: (isleniyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<RolSilState, FormData>(async (onceki, form) => {
    const sonuc = await rolSilAction(onceki, form);
    if (sonuc.done) onBitti();
    return sonuc;
  }, { deneme: 0 });
  const durumBildir = useEffectEvent(onIsleniyor);

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  return (
    <form action={action} aria-label="Rolü sil" className="grid gap-4">
      <input type="hidden" name="id" value={rol.id} />
      <p className="font-medium break-words">{rol.name} rolü silinsin mi?</p>
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button id="sil-vazgec" type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-red-800 px-4 py-2 text-sm text-white hover:bg-red-900 disabled:opacity-60">
          {pending ? "İşleniyor…" : "Sil"}
        </button>
      </div>
    </form>
  );
}
