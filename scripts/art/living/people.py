"""Build a resident as one skinned draw at each of the three view distances."""

import coiffure
import fieldwork
import kettle
import mantles
import outfit
import portrait
import sleeves
import trades
import village_hair
from tailoring import Pattern
from wardrobe import DYES


def build(m, style):
    fit = Pattern(m, style)
    portrait.build(m, style, fit.male)
    if m.name in DYES:
        coiffure.build(m, style)
    else:
        village_hair.build(m, style)
    kettle.head_size(m)
    fit.trousers()
    fit.torso()
    fit.waistband()
    outfit.equip(fit)
    mantles.dress(fit)
    trades.uniform(fit)
    for s in (-1, 1):
        prop, wrist = sleeves.arm(fit, s)
        if not trades.implements(fit, wrist, prop):
            fieldwork.carry(fit, wrist, prop)
    kettle.stature(m)
