import { useEffect, useRef, useState } from "react";
import { History, ChevronDown, Trash2 } from "lucide-react";
import { Button } from "./ui/button";
import type { StudySummary } from "../api/studyApi";
import { cn } from "@/lib/utils";

interface Props {
  /** Historial (más reciente primero), tal como lo devuelve `GET /api/studies`. */
  studies: StudySummary[];
  /** Restaurar el estudio elegido. */
  onRestore: (id: number) => void;
  /** Borrar un estudio del historial (pide confirmación antes). */
  onDelete: (id: number) => void;
  align?: "left" | "center";
}

const formatDate = (iso: string) =>
  new Date(iso).toLocaleString(undefined, {
    dateStyle: "short",
    timeStyle: "short",
  });

/**
 * Botón desplegable "Historial de estudios": lista los estudios guardados con
 * su fecha y cantidad de muestras; elegir uno lo restaura. No restaura nada
 * por su cuenta (Principio III): solo actúa ante el click del usuario.
 */
export function StudyHistoryMenu({
  studies,
  onRestore,
  onDelete,
  align = "left",
}: Props) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement | null>(null);

  // Cerrar el desplegable al hacer click fuera de él.
  useEffect(() => {
    if (!open) return;
    function onDocMouseDown(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    }
    document.addEventListener("mousedown", onDocMouseDown);
    return () => document.removeEventListener("mousedown", onDocMouseDown);
  }, [open]);

  if (studies.length === 0) return null;

  return (
    <div ref={ref} className="relative">
      <Button
        variant="ghost"
        onClick={() => setOpen((v) => !v)}
        aria-haspopup="menu"
        aria-expanded={open}
      >
        <History aria-hidden />
        Historial de estudios ({studies.length})
        <ChevronDown aria-hidden />
      </Button>
      {open && (
        <ul
          role="menu"
          aria-label="Historial de estudios"
          className={cn(
            "absolute top-[calc(100%+4px)] z-20 m-0 max-h-72 min-w-72 list-none overflow-y-auto rounded-md border border-border bg-popover p-1 text-left text-popover-foreground shadow-lg",
            align === "center" ? "left-1/2 -translate-x-1/2" : "left-0"
          )}
        >
          {studies.map((s) => (
            <li key={s.id} role="none" className="flex items-center gap-1">
              <button
                type="button"
                role="menuitem"
                onClick={() => {
                  setOpen(false);
                  onRestore(s.id);
                }}
                className="flex-1 rounded px-2.5 py-1.5 text-left text-sm hover:bg-accent hover:text-accent-foreground"
              >
                <span className="block font-medium">{s.name}</span>
                <span className="block text-xs text-muted-foreground">
                  {formatDate(s.savedAt)} · {s.sampleCount} muestras
                </span>
              </button>
              <button
                type="button"
                aria-label={`Borrar ${s.name}`}
                onClick={() => {
                  if (window.confirm(`¿Borrar "${s.name}" del historial?`))
                    onDelete(s.id);
                }}
                className="rounded p-1.5 text-muted-foreground hover:bg-accent hover:text-red-400"
              >
                <Trash2 aria-hidden className="size-4" />
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
