"""Build a resident as one skinned draw at each of the three view distances."""

import coiffure
import fieldwork
import mantles
import outfit
import portrait
import sleeves
from tailoring import Pattern


def build(m, style):
    fit = Pattern(m, style)
    portrait.build(m, style, fit.male)
    coiffure.build(m, style)
    fit.trousers()
    fit.torso()
    fit.waistband()
    outfit.equip(fit)
    mantles.dress(fit)
    for s in (-1, 1):
        prop, wrist = sleeves.arm(fit, s)
        fieldwork.carry(fit, wrist, prop)
