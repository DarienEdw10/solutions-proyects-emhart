import sys
import time
from datetime import datetime
from pathlib import Path

# Asegura que encuentre evaluar_anomalias.py y conexion.py sin importar desde qué carpeta se ejecute
BASE_DIR = Path(__file__).resolve().parent
if str(BASE_DIR) not in sys.path:
    sys.path.insert(0, str(BASE_DIR))

from evaluar_anomalias import evaluar_ultimos_disparos

INTERVALO_SEGUNDOS = 4

def iniciar_monitor_vivo():
    print("=" * 78)
    print(" MONITOR IA EN TIEMPO REAL (ISOLATION FOREST) — SISTEMA TUCKER")
    print(f" Frecuencia de evaluación: cada {INTERVALO_SEGUNDOS} segundos (Ctrl+C para detener)")
    print("=" * 78)

    ciclo = 0
    while True:
        try:
            ciclo += 1
            ahora = datetime.now().strftime("%H:%M:%S")
            print(f"\n>>> Ciclo #{ciclo} [{ahora}] Evaluando últimos disparos por celda y salida...")
            evaluar_ultimos_disparos()
            time.sleep(INTERVALO_SEGUNDOS)
        except KeyboardInterrupt:
            print("\n[DETENIDO] Monitor IA en vivo finalizado por el usuario.")
            break
        except Exception as ex:
            print(f"\n[ERROR] Fallo temporal en el ciclo #{ciclo}: {ex}")
            print(f"Reintentando en {INTERVALO_SEGUNDOS} segundos...")
            time.sleep(INTERVALO_SEGUNDOS)

if __name__ == "__main__":
    iniciar_monitor_vivo()