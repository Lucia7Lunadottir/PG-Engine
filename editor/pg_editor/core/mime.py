"""Что перетаскивают мышью между панелями."""

ENTITY = "application/x-pg-entity"          # id объектов сцены через запятую


def entity_ids(mime):
    return [part for part in bytes(mime.data(ENTITY)).decode(errors="replace").split(",") if part]
