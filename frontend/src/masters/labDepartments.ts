/**
 * The laboratory departments offered in the Test Master, and the one each
 * test category implies.
 *
 * This mirrors `LabDepartments` in `SivayaanHMS.Core`, which is the real
 * source of truth: the server resolves the department when it prints, so
 * nothing here can change what comes out on paper. These two are only the
 * suggestion list and the greyed-out placeholder that tells the user what
 * leaving the field blank will give them. If they ever drift, a clinic sees a
 * stale suggestion and still prints the right heading.
 *
 * The field takes any text - a lab running a department nobody here thought
 * of should not have to wait for a release to name it.
 */
export const LAB_DEPARTMENTS = [
  'Biochemistry',
  'Clinical Pathology',
  'Cytology',
  'Hematology',
  'Histopathology',
  'Hormones',
  'Immunology',
  'Microbiology',
  'Molecular Biology',
  'Serology',
] as const;

/**
 * Category (lower-cased) to the department it implies. Where a category could
 * sit in two places this follows a working diagnostic centre's own choice:
 * immunoassays - thyroid, B12, tumour markers - are reported from Immunology
 * rather than Biochemistry.
 */
export const DEPARTMENT_FOR_CATEGORY: Record<string, string> = {
  'hematology': 'Hematology',
  'haematology': 'Hematology',
  'coagulation': 'Hematology',
  'biochemistry': 'Biochemistry',
  'electrolytes': 'Biochemistry',
  'cardiac': 'Biochemistry',
  'diabetes': 'Biochemistry',
  'thyroid': 'Immunology',
  'vitamins': 'Immunology',
  'tumour markers': 'Immunology',
  'tumor markers': 'Immunology',
  'immunology': 'Immunology',
  'hormones': 'Hormones',
  'serology': 'Serology',
  'urine': 'Clinical Pathology',
  'stool': 'Clinical Pathology',
  'semen': 'Clinical Pathology',
  'clinical pathology': 'Clinical Pathology',
  'microbiology': 'Microbiology',
  'culture': 'Microbiology',
  'histopathology': 'Histopathology',
  'biopsy': 'Histopathology',
  'cytology': 'Cytology',
};
