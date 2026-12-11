-- Fills the load-test clinics (Tenants whose slug starts "lt") with a year of work.
-- Run by dev\Run-LoadTest.ps1 against sivayaanhms_loadtest only - never a clinic's database.
-- psql variables: patients, products, days, visits_per_day, sales_per_day.
\set ON_ERROR_STOP 1

CREATE TEMP TABLE lt AS
    SELECT "Id" AS tid, row_number() OVER (ORDER BY "Slug") AS n FROM "Tenants" WHERE "Slug" LIKE 'lt%';
SELECT count(*) AS clinics FROM lt;

-- Three doctors a clinic.
INSERT INTO "Doctors" ("Id", "TenantId", "Name", "Speciality", "ConsultationFee", "IsActive", "OpdValidDays", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), tid, 'Dr Load ' || d, 'General Physician', 300, TRUE, 0, '\x01'::bytea, now(), FALSE
FROM lt, generate_series(1, 3) d;

-- Patients: names a receptionist would type, ten-digit numbers written a few ways.
INSERT INTO "Patients" ("Id", "TenantId", "PatientNo", "Name", "Phone", "Gender", "Age", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), tid, 'P' || lpad(i::text, 6, '0'),
       (ARRAY['Ravi','Lakshmi','Priya','Anika','Harsha','Srinu','Kavya','Arjun','Meena','Suresh'])[1 + i % 10] || ' ' ||
       (ARRAY['Kumar','Devi','Sharma','Reddy','Rao','Naidu','Varma','Iyer','Khan','Das'])[1 + (i / 10) % 10] || ' ' || i,
       CASE i % 3 WHEN 0 THEN '+91 ' ELSE '' END || (9000000000 + (n * 1000003 + i * 7919) % 999999999)::text,
       1 + i % 2, 1 + i % 80, '\x01'::bytea, now() - make_interval(mins => i), FALSE
FROM lt, generate_series(1, :patients) i;

-- Medicines.
INSERT INTO "Products" ("Id", "TenantId", "Name", "GenericName", "Manufacturer", "DispensingUnit", "UnitsPerPack", "AllowLooseSale",
                        "HsnCode", "GstRate", "Schedule", "ReorderLevel", "IsActive", "SearchKey", "NearKey", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), tid,
       (ARRAY['Paracetamol','Amoxicillin','Cetirizine','Pantoprazole','Metformin','Azithromycin','Ibuprofen','Omeprazole','Atorvastatin','Dolo'])[1 + i % 10] || ' ' || (100 + i) || 'mg',
       (ARRAY['paracetamol','amoxicillin','cetirizine','pantoprazole','metformin','azithromycin','ibuprofen','omeprazole','atorvastatin','paracetamol'])[1 + i % 10],
       'Pharma ' || (i % 40), 1, 10, TRUE, '3004', 12, 0, CASE WHEN i % 50 = 0 THEN 20 ELSE 0 END, TRUE,
       'lt-key-' || i, 'lt-near-' || i, '\x01'::bytea, now(), FALSE
FROM lt, generate_series(1, :products) i;

-- One batch of each, in stock.
INSERT INTO "Batches" ("Id", "TenantId", "ProductId", "BatchNo", "ExpiryDate", "Mrp", "PurchaseRate", "QtyOnHand", "UnitsPerPack",
                       "FreePacks", "PacksReceived", "ReceivedOn", "IsProvisional", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), "TenantId", "Id", 'B1', now() + interval '2 years', 50, 35, 1000, 10, 0, 100, now() - interval '1 year', FALSE,
       '\x01'::bytea, now(), FALSE
FROM "Products" WHERE "TenantId" IN (SELECT tid FROM lt);

CREATE TEMP TABLE lb AS
    SELECT b."TenantId" AS tid, row_number() OVER (PARTITION BY b."TenantId" ORDER BY p."SearchKey") AS rn,
           b."Id" AS batch, p."Id" AS product, p."Name" AS name
    FROM "Batches" b JOIN "Products" p ON p."Id" = b."ProductId" WHERE b."TenantId" IN (SELECT tid FROM lt);
CREATE INDEX ON lb (tid, rn);

CREATE TEMP TABLE lp AS
    SELECT "TenantId" AS tid, row_number() OVER (PARTITION BY "TenantId" ORDER BY "PatientNo") AS rn, "Id" AS id
    FROM "Patients" WHERE "TenantId" IN (SELECT tid FROM lt);
CREATE INDEX ON lp (tid, rn);
CREATE TEMP TABLE ld AS
    SELECT "TenantId" AS tid, row_number() OVER (PARTITION BY "TenantId" ORDER BY "Name") AS rn, "Id" AS id
    FROM "Doctors" WHERE "TenantId" IN (SELECT tid FROM lt);
CREATE INDEX ON ld (tid, rn);

-- OPD visits: today's are waiting in the queue, earlier ones seen and paid.
INSERT INTO "Visits" ("Id", "TenantId", "VisitNo", "TokenNo", "ScheduledOn", "Status", "PatientId", "DoctorId", "Fee", "FeePaid",
                      "FeePaidOn", "FeePaymentMode", "FeeReceiptNo", "Complaint", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), v.tid, 'V' || v.day || '-' || v.k, v.k,
       date_trunc('day', now()) - make_interval(days => v.day) + make_interval(mins => 540 + v.k * 5),
       CASE WHEN v.day = 0 THEN 2 ELSE 4 END, p.id, d.id, 300, v.day > 0,
       CASE WHEN v.day > 0 THEN date_trunc('day', now()) - make_interval(days => v.day) + make_interval(mins => 540 + v.k * 5) END,
       CASE WHEN v.day > 0 THEN 1 + v.k % 2 END,
       CASE WHEN v.day > 0 THEN 'R' || v.day || '-' || v.k END,
       (ARRAY['fever','cough and cold','follow-up','headache','body pain'])[1 + v.k % 5],
       '\x01'::bytea, now(), FALSE
FROM (SELECT tid, day, k FROM lt, generate_series(0, :days - 1) day, generate_series(1, :visits_per_day) k) v
JOIN lp p ON p.tid = v.tid AND p.rn = 1 + (v.day * :visits_per_day + v.k) % :patients
JOIN ld d ON d.tid = v.tid AND d.rn = 1 + v.k % 3;

-- Pharmacy bills.
INSERT INTO "Sales" ("Id", "TenantId", "BillNo", "BillDate", "CustomerName", "GrossAmount", "DiscountAmount", "TaxableAmount",
                     "CgstAmount", "SgstAmount", "RoundOff", "NetAmount", "PaymentMode", "Status", "IsTaxInvoice", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), tid, 'S' || day || '-' || k,
       date_trunc('day', now()) - make_interval(days => day) + make_interval(mins => 540 + k * 7),
       'Walk-in', 250, 0, 223.21, 13.39, 13.40, 0, 250, 1 + k % 3, 1, FALSE, '\x01'::bytea, now(), FALSE
FROM lt, generate_series(0, :days - 1) day, generate_series(1, :sales_per_day) k;

-- Three lines a bill, as a real bill has.
INSERT INTO "SaleItems" ("Id", "TenantId", "SaleId", "ProductId", "BatchId", "ProductName", "BatchNo", "ExpiryDate", "HsnCode", "Quantity",
                         "UnitsPerPack", "Mrp", "DiscountPercent", "GstRate", "TaxableAmount", "GstAmount", "LineTotal", "RowVersion", "CreatedAt", "IsDeleted")
SELECT gen_random_uuid(), s."TenantId", s."Id", b.product, b.batch, b.name, 'B1', now() + interval '2 years', '3004', 10,
       10, 50, 0, 12, 74.40, 8.93, 83.33, '\x01'::bytea, now(), FALSE
FROM "Sales" s
CROSS JOIN generate_series(1, 3) line
JOIN lb b ON b.tid = s."TenantId" AND b.rn = 1 + (abs(hashtext(s."BillNo")) + line * 7) % :products
WHERE s."TenantId" IN (SELECT tid FROM lt);

-- Only this application's tables: the role may not analyze the system catalogs.
ANALYZE "Patients", "Products", "Batches", "Visits", "Sales", "SaleItems", "Doctors";

SELECT (SELECT count(*) FROM "Patients") AS patients, (SELECT count(*) FROM "Visits") AS visits,
       (SELECT count(*) FROM "Sales") AS sales, (SELECT count(*) FROM "SaleItems") AS bill_lines, (SELECT count(*) FROM "Products") AS products;
