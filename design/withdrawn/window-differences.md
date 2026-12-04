# Where the two windows differ, on purpose

> **Withdrawn 2026-12-04.** The Eto window was dropped: its Windows backends need the Windows API Code Pack, whose
> terms clash with the AGPL fallback. Kept for the record.

The Avalonia and Eto windows show the same tabs, in the same order, with the same words. A GUI review of both on
2026-12-03 (UX15) listed every difference; crcrewso kept these, and the rest were fixed. Before "fixing" one of these,
read why it is there; when you add one, add it here.

| | Difference | Why |
|---|---|---|
| P1 | Eto's Energy, Field, Algorithm and Chamber filters open a small window of check boxes, titled with what it lists; Avalonia's are dropdowns | Eto has no check-box dropdown, and its menus close after each click (`CheckListButton`) |
| P3 | *Help (F1)* is placed by an overlay (Avalonia), GTK's action widget, or a WPF adorner (Eto) | Each toolkit needs its own way; all land beside the tabs |
| P4 | The two scans tabs differ: Doses vs scans has a plan label filter, an Algorithm filter, several rows at once and one header fix; Scans vs scans has aliases, a reference set, one row at a time, two header fixes, and Constancy and Ambiguous columns | Their data differ |
| P6 | Settings' numbers are steppers in Eto, text boxes in Avalonia | Each toolkit's own number control. The scans tabs' criterion boxes are text boxes in both: a row of GTK steppers ran past the window (C13) |
| P7 | *Match doses by* has one hover text for the whole list in Eto, one per choice in Avalonia | Eto's radio button list can't give a choice its own |
| P8 | Eto writes the sort arrow into the column header's text | Eto 2.13 has no sort indicator |
| P9 | The header-fix dialog's buttons sit on the platform's button bar in Eto, in a fixed row on the right in Avalonia | Each platform's convention |

P2 (Doses vs doses filters in Avalonia only) and P5 (the scans figures' zoom) were differences once; both windows now
have the filters, and both scans figures zoom the same way.
