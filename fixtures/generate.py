"""Regenerate fictional sources for local retrieval tests."""
from pathlib import Path
from docx import Document
from docx.shared import Pt, RGBColor
from openpyxl import Workbook
from openpyxl.styles import PatternFill, Font, Alignment
from reportlab.pdfgen import canvas
from reportlab.lib.utils import simpleSplit

root = Path(__file__).parent
for folder in ['hr','policy','bank-zpb','bank-01']:
    (root/folder).mkdir(exist_ok=True)

def pdf(folder,title,sections):
    out = canvas.Canvas(str(root/folder/(title+'.pdf')),pagesize=(595,842),invariant=1)
    out.setTitle(title)
    for page,(heading,rule,example) in enumerate(sections,1):
        out.setFillColorRGB(.07,.15,.31)
        out.rect(0,670,595,172,fill=1,stroke=0)
        out.setFillColorRGB(.55,.88,.94)
        out.setFont('Helvetica-Bold',11)
        out.drawString(48,790,'Arm.AI Hub    /    '+title.upper())
        out.setFillColorRGB(1,1,1)
        out.setFont('Helvetica-Bold',24)
        out.drawString(48,720,heading)
        for y,label,text in [(600,'PROCEDURE',rule),(390,'WORKED EXAMPLE',example)]:
            out.setFillColorRGB(.12,.37,.64)
            out.setFont('Helvetica-Bold',11)
            out.drawString(48,y,label)
            out.setFillColorRGB(.08,.16,.27)
            out.setFont('Helvetica',15)
            for i,line in enumerate(simpleSplit(text,'Helvetica',15,480)):
                out.drawString(48,y-35-i*24,line)
        out.setFont('Helvetica',10)
        out.drawString(48,48,'FICTIONAL TRAINING MATERIAL   /   DEC 2026')
        out.drawRightString(547,48,f'{page}  /  {len(sections)}')
        out.showPage()
    out.save()

def word(folder,title,sections):
    doc=Document()
    doc.core_properties.author='Arm.AI Hub'
    doc.styles['Normal'].font.name='Calibri'
    doc.styles['Normal'].font.size=Pt(12)
    doc.add_heading(title,0)
    for heading,body in sections:
        doc.add_heading(heading,1)
        doc.add_paragraph(body)
    doc.sections[0].footer.paragraphs[0].add_run('Arm.AI Hub   /   FICTIONAL TRAINING MATERIAL').font.color.rgb=RGBColor.from_string('345B82')
    doc.save(root/folder/(title+'.docx'))

def excel(folder,title,sheets):
    book=Workbook()
    book.remove(book.active)
    for name,rows in sheets:
        sheet=book.create_sheet(name)
        for i,row in enumerate(rows,1):
            sheet.append(row)
            sheet.row_dimensions[i].height=28
            for cell in sheet[i]:
                cell.fill=PatternFill('solid',fgColor='193B66' if i==1 else ('EDF5FC' if i%2==0 else 'FFFFFF'))
                cell.font=Font(name='Calibri',size=11,bold=i==1,color='FFFFFF' if i==1 else '163254')
                cell.alignment=Alignment(vertical='center',indent=1)
                col=sheet.column_dimensions[cell.column_letter]
                col.width=max(col.width,len(str(cell.value))+6)
        sheet.freeze_panes='B2'
        sheet.auto_filter.ref=sheet.dimensions
        sheet.oddFooter.left.text='Synthetic Arm.AI Hub records'
    book.save(root/folder/(title+'.xlsx'))

pdf('hr','Employee benefits',[
 ('Learning allowance','Every employee has an annual learning allowance of AED 4,800. Submit a course outline to your manager before booking.','A course costing AED 1,200 leaves AED 3,600 available for the rest of the year.'),
 ('Home office reimbursement','The home office equipment reimbursement cap is AED 1,750 every two years. Attach an itemized receipt to a Workplace request.','A standing desk costing AED 1,900 qualifies for reimbursement of AED 1,750.'),
 ('Volunteer leave','Employees receive three paid volunteer days per calendar year. Request approval five working days in advance.','Choose Community Service in the absence portal and attach the event invitation.'),
 ('Language classes','The language program provides twelve group sessions per quarter. Registration opens on the first Monday of the quarter.','Contact the Learning team for the French and Arabic schedules.')])
word('hr','Workplace handbook',[
 ('Hybrid work','Team members may work remotely two days per week. Tuesday is the shared office day.'),
 ('Office relocation','Notify Facilities ten business days before moving desks. Use form MOVE-14 in the workplace portal.'),
 ('Mentoring','The mentoring cycle lasts six months. New pairs meet twice a month and record goals in Growth Hub.'),
 ('Internal transfers','After nine months in a role an employee may apply for an internal transfer. Contact Olga Ivanova for guidance.')])
excel('hr','Training calendar',[('Courses',[['Course','Date','Seats','Instructor'],['Data storytelling','2027-02-08',18,'Elena Orlova'],['Product discovery','2027-03-14',24,'Anna Volkova'],['Client facilitation','2027-04-20',16,'Vasya Pupkin']])])
pdf('policy','Client delivery standards',[
 ('Kickoff preparation','Send the kickoff agenda three business days before the workshop. Include objectives, decisions and named owners.','A Thursday meeting requires the agenda by Monday.'),
 ('Escalation window','A red delivery milestone must be escalated to the account director within four working hours.','Record the impact, proposed recovery date and responsible lead in the delivery register.'),
 ('Client acceptance','Archive the signed acceptance form in the project workspace within two working days. Use template ACC-42.','The service owner attaches the approved scope and records the final decision.'),
 ('Quarterly reviews','Hold a quarterly service review within fifteen days of quarter end. Present usage, delivery quality and outstanding actions.','The engagement lead schedules the session and shares the summary with participants.')])
word('policy','Workshop playbook',[
 ('Recording consent','Obtain written consent from every participant before recording client workshops.'),
 ('Translation','Request an interpreter through the language desk at least seven business days before a client workshop.'),
 ('Follow-up','Share the decision log with the workshop sponsor within 24 hours. Include a responsible owner for every action.')])
for folder,bank,launch,lead,amount,second in [
 ('bank-zpb','ZhopPromBank','2027-03-18','Vasya Pupkin',420000,'Compass'),
 ('bank-01','Cedar Bank','2027-06-22','Elena Orlova',635000,'Harbor')]:
    excel(folder,bank+' portfolio',[
      ('Milestones',[['Bank','Project','Launch date','Lead','Budget AED','Stage'],
        [bank,'Aurora',launch,lead,amount,'Pilot'],[bank,second,'2027-09-14',lead,amount//2,'Discovery']]),
      ('Workshops',[['Bank','Program','Workshop date','Location'],[bank,second,'2027-02-15','Studio 4'],[bank,'Aurora','2027-01-28','Studio 7']])])
    word(folder,bank+' steering notes',[
      ('Steering committee',f'{bank} holds its steering meeting on the second Wednesday of each month. The chair is {lead}.'),
      (second,f'The {second} project at {bank} is testing a multilingual customer onboarding journey with 36 volunteers.'),
      ('Reporting',f'{lead} sends a weekly status report to the {bank} sponsor every Thursday.')])
