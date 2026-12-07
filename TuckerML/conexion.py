import json
import pyodbc
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent

PREFERENCIA_DRIVERS = [
    "ODBC Driver 18 for SQL Server",
    "ODBC Driver 17 for SQL Server",
    "ODBC Driver 13 for SQL Server",
    "SQL Server Native Client 11.0",
    "SQL Server"
]

def cargar_config():
    with open(BASE_DIR / "config_ml.json", "r", encoding="utf-8") as f:
        return json.load(f)

def resolver_driver(driver_configurado: str) -> str:
    disponibles = pyodbc.drivers()
    if driver_configurado in disponibles:
        return driver_configurado
    for candidato in PREFERENCIA_DRIVERS:
        if candidato in disponibles:
            return candidato
    raise RuntimeError(
        f"No se encontró ningún controlador ODBC de SQL Server. Disponibles: {disponibles}"
    )

def obtener_conexion():
    cfg = cargar_config()["sql_server"]
    driver = resolver_driver(cfg.get("driver", ""))
    extra_ssl = "Encrypt=no;TrustServerCertificate=yes;" if "ODBC Driver" in driver else ""

    if cfg.get("trusted_connection", False):
        conn_str = (
            f"DRIVER={{{driver}}};"
            f"SERVER={cfg['server']};"
            f"DATABASE={cfg['database']};"
            "Trusted_Connection=yes;"
            f"{extra_ssl}"
        )
    else:
        conn_str = (
            f"DRIVER={{{driver}}};"
            f"SERVER={cfg['server']};"
            f"DATABASE={cfg['database']};"
            f"UID={{{cfg['uid']}}};"
            f"PWD={{{cfg['pwd']}}};"
            f"{extra_ssl}"
        )
    return pyodbc.connect(conn_str)