import joblib
import numpy as np
import pandas as pd
from conexion import cargar_config, obtener_conexion, BASE_DIR

def convertir_a_porcentaje_riesgo(raw_score: float) -> float:
    """
    En IsolationForest, decision_function > 0 indica comportamiento normal
    y < 0 indica anomalía. Mapeamos [-0.15, +0.15] a [100%, 0%].
    """
    riesgo = ((0.15 - raw_score) / 0.30) * 100.0
    return round(float(np.clip(riesgo, 0.0, 100.0)), 1)

def evaluar_ultimos_disparos():
    cfg = cargar_config()["modelo"]
    carpeta = BASE_DIR / cfg["carpeta_modelos"]
    umbral_alerta = cfg["umbral_alerta_pct"]

    query_ultimos = """
        WITH UltimoPorSalida AS (
            SELECT
                p.id_registro,
                p.Identificador_ID AS IdMaquina,
                p.Salida,
                p.Fecha,
                p.estatus_calidad,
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
              AND p.Salida BETWEEN 1 AND 5
        )
        SELECT * FROM UltimoPorSalida WHERE rn = 1;
    """

    with obtener_conexion() as conn:
        df_ultimos = pd.read_sql(query_ultimos, conn)
        cursor = conn.cursor()

        print("=" * 78)
        print(" EVALUACIÓN DE ANOMALÍAS MULTIVARIABLE — SISTEMA TUCKER")
        print("=" * 78)

        for _, row in df_ultimos.iterrows():
            id_maq = int(row["IdMaquina"])
            salida = int(row["Salida"])
            ruta_modelo = carpeta / f"modelo_MAQ{id_maq}_S{salida}.joblib"

            if not ruta_modelo.exists():
                continue

            artefacto = joblib.load(ruta_modelo)
            features = artefacto["features"]
            scaler = artefacto["scaler"]
            clf = artefacto["modelo"]
            medias = artefacto["medias"]
            stds = artefacto["stds"]

            vector = np.array([[row[f] for f in features]], dtype=float)
            if np.isnan(vector).any():
                continue

            vector_scaled = scaler.transform(vector)

            raw_score = clf.decision_function(vector_scaled)[0]
            puntaje_pct = convertir_a_porcentaje_riesgo(raw_score)
            es_anomalia = 1 if puntaje_pct >= umbral_alerta else 0

            # Identificar qué variable se alejó más de su media histórica (Z-score sin división por cero)
            diferencias = np.abs(vector[0] - medias)
            z_scores = np.divide(
                diferencias,
                stds,
                out=np.zeros_like(diferencias, dtype=float),
                where=stds > 1e-6
            )
            idx_max = int(np.argmax(z_scores))
            var_culpable = features[idx_max]
            valor_actual = vector[0][idx_max]
            media_hist = medias[idx_max]

            if es_anomalia:
                diagnostico = (
                    f"Combinación atípica ({puntaje_pct}%): {var_culpable} en {valor_actual:.1f} "
                    f"(patrón normal ~{media_hist:.1f}) aun con resto de parámetros en rango."
                )
            else:
                diagnostico = f"Correlación multivariable normal ({puntaje_pct}% riesgo)."

            # Upsert en emhart.analisis_anomalias
            cursor.execute("""
                MERGE emhart.analisis_anomalias AS target
                USING (SELECT ? AS IdMaquina, ? AS Salida) AS source
                ON (target.IdMaquina = source.IdMaquina AND target.Salida = source.Salida)
                WHEN MATCHED THEN
                    UPDATE SET
                        UltimoIdRegistro = ?,
                        FechaEvaluacion = GETDATE(),
                        PuntajeAnomalia = ?,
                        EsAnomalia = ?,
                        VariablePrincipal = ?,
                        DiagnosticoIA = ?,
                        MuestrasEntrenadas = ?
                WHEN NOT MATCHED THEN
                    INSERT (IdMaquina, Salida, UltimoIdRegistro, PuntajeAnomalia, EsAnomalia, VariablePrincipal, DiagnosticoIA, MuestrasEntrenadas)
                    VALUES (?, ?, ?, ?, ?, ?, ?, ?);
            """, (
                id_maq, salida,
                int(row["id_registro"]), puntaje_pct, es_anomalia, var_culpable, diagnostico, artefacto["n_muestras"],
                id_maq, salida, int(row["id_registro"]), puntaje_pct, es_anomalia, var_culpable, diagnostico, artefacto["n_muestras"]
            ))

            estado_tag = "ALERTA IA" if es_anomalia else "NORMAL   "
            print(f"[{estado_tag}] MAQ-{id_maq} S{salida} | Riesgo: {puntaje_pct:5.1f}% | Foco: {var_culpable:<11} | {diagnostico}")

        conn.commit()
    print("=" * 78)

if __name__ == "__main__":
    evaluar_ultimos_disparos()