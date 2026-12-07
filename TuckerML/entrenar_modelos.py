import os
import joblib
import numpy as np
import pandas as pd
from pathlib import Path
from sklearn.ensemble import IsolationForest
from sklearn.preprocessing import StandardScaler
from conexion import cargar_config, obtener_conexion, BASE_DIR

FEATURES = ["Corriente", "VolArc", "Energia", "Tiempo", "Penetracion", "Elevacion", "Caida"]

def entrenar_todos():
    cfg = cargar_config()["modelo"]
    carpeta = BASE_DIR / cfg["carpeta_modelos"]
    carpeta.mkdir(parents=True, exist_ok=True)

    min_muestras = cfg["min_muestras_entrenamiento"]
    ventana = cfg["ventana_entrenamiento"]
    contaminacion = cfg["contaminacion"]

    print("=" * 72)
    print(" ENTRENAMIENTO ISOLATION FOREST MULTIVARIABLE — AUTOTEK TUCKER")
    print("=" * 72)

    query = f"""
        WITH DatosOK AS (
            SELECT
                p.Identificador_ID AS IdMaquina,
                m.IdMaquina AS CodigoMaquina,
                COALESCE(m.Celda, m.IdMaquina) AS AreaCelda,
                p.Salida,
                CAST(p.Corriente AS FLOAT) AS Corriente,
                CAST(p.VolArc AS FLOAT) AS VolArc,
                CAST(p.Energia AS FLOAT) AS Energia,
                CAST(p.Tiempo AS FLOAT) AS Tiempo,
                CAST(p.Penetracion AS FLOAT) AS Penetracion,
                CAST(p.Elevacion AS FLOAT) AS Elevacion,
                CAST(p.Caida AS FLOAT) AS Caida,
                ROW_NUMBER() OVER (
                    PARTITION BY p.Identificador_ID, p.Salida
                    ORDER BY p.Fecha DESC, p.id_registro DESC
                ) AS rn
            FROM emhart.parametros p
            INNER JOIN emhart.maquinas m ON p.Identificador_ID = m.Id
            WHERE m.Activo = 1
              AND p.estatus_calidad = 'OK'
              AND p.Salida BETWEEN 1 AND 5
              AND p.Corriente IS NOT NULL
              AND p.VolArc IS NOT NULL
              AND p.Energia IS NOT NULL
              AND p.Tiempo IS NOT NULL
              AND p.Penetracion IS NOT NULL
              AND p.Elevacion IS NOT NULL
              AND p.Caida IS NOT NULL
        )
        SELECT * FROM DatosOK WHERE rn <= {ventana};
    """

    with obtener_conexion() as conn:
        df = pd.read_sql(query, conn)

    if df.empty:
        print("[AVISO] No hay registros OK suficientes en emhart.parametros.")
        return

    grupos = df.groupby(["IdMaquina", "CodigoMaquina", "AreaCelda", "Salida"])
    modelos_guardados = 0

    for (id_maq, cod_maq, area, salida), grupo in grupos:
        n = len(grupo)
        if n < min_muestras:
            print(f"[OMITIDO] {cod_maq} ({area}) Salida {salida}: solo {n} muestras OK (mínimo {min_muestras}).")
            continue

        X = grupo[FEATURES].values

        # Escalar variables para que Corriente (~1200 A) no opaque a VolArc (~22 V) o Penetración
        scaler = StandardScaler()
        X_scaled = scaler.fit_transform(X)

        clf = IsolationForest(
            n_estimators=120,
            contamination=contaminacion,
            random_state=42,
            n_jobs=-1
        )
        clf.fit(X_scaled)

        # Guardar artefacto completo (modelo + escalador + línea base para explicabilidad)
        artefacto = {
            "id_maquina": int(id_maq),
            "codigo_maquina": cod_maq,
            "area_celda": area,
            "salida": int(salida),
            "features": FEATURES,
            "scaler": scaler,
            "modelo": clf,
            "medias": np.mean(X, axis=0),
            "stds": np.std(X, axis=0),
            "n_muestras": int(n)
        }

        ruta_archivo = carpeta / f"modelo_MAQ{id_maq}_S{salida}.joblib"
        joblib.dump(artefacto, ruta_archivo, compress=3)
        peso_kb = os.path.getsize(ruta_archivo) / 1024.0
        modelos_guardados += 1

        print(f"[OK] {cod_maq:<8} | {area:<14} | Salida {salida} | N={n:<4} | Archivo: {ruta_archivo.name} ({peso_kb:.1f} KB)")

    print("-" * 72)
    print(f"Proceso finalizado. Total de micro-modelos generados: {modelos_guardados}")
    print("=" * 72)

if __name__ == "__main__":
    entrenar_todos()