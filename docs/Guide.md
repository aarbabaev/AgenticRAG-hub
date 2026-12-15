# Using Arm.AI Hub

[Overview](../README.md) · [Architecture](Architecture.md) · [Data sources](Data.md) · [Operations](Operations.md)

These screenshots show the local installation with fictional records. The sidebar history area is masked in the overview. No credentials are needed to read this guide.

## 1. Sign in

Open [Arm.AI Hub](http://127.0.0.1:5210/) on the host computer and choose **Sign in with Keycloak**. Use the username and password from the matching line in the local accounts file described in [setup](../README.md). Copy only the characters after the equals sign. The separate Keycloak administrator manages authentication.

![Arm.AI Hub sign-in card](images/login.png)

Anna has administrative access. Ivan initially sees People and HR only. To compare accounts, use the sign-out control at the bottom of the sidebar and sign in again.

Choose **Theme** on the sign-in card or above the profile in the sidebar. **System** follows the operating system in real time. **Light** and **Dark** override it. Each origin remembers the selection in browser storage.

The [guest sign-in page](https://auth.arm.ai-hub.aarbabaev.dev/) shows the shared demo credentials. They only work in the isolated guest environment. Ask “Who is the admin?” to see the configured contact address.

![Dark guest login](images/guest-login.png)

## Administrator diagnostics

Turn on **Debug Mode** in the workspace header before asking a question. The trace shows the source and destination of each gateway call, the routing rule, start offset, duration and evidence count. Parallel calls can overlap. A dependent People lookup uses structured leads from the bank result. Access checks use the server-side administrator flag. Traces disappear on reload and are excluded from persisted turns.

![Administrator trace for a bank and employee lookup](images/debug.png)

## 2. Ask a question

![Workspace with five authorized topics and suggested questions](images/workspace.png)

- **All topics** lets Hub select one or more specialists. Choose this for questions involving several domains.
- A named topic limits the request to that service. Selecting another topic starts a fresh conversation.
- Select an example or type a question. Enter sends it. Shift+Enter inserts a line break.
- **Stop generation** cancels a pending response. Only completed answers are saved.

Try asking when Aurora launches at Cedar Bank and at ArMoney Bank. The two portfolios use the same project name with different dates. A correct comparison gives June 22 and March 18, 2027 respectively.

## 3. Check the evidence

![A three-service answer with the bank portfolio, client policy and employee directory](images/answer.png)

The heading shows which specialists contributed. The spreadsheet link opens a row from the Milestones sheet. The PDF link opens page 2. Directory entries and manual policies appear as labels. For a detailed trace, see [the three-service example](Architecture.md#a-question-involving-three-services).

Ask **What is the email of that project lead?** in the same conversation. The previous answer provides the name needed to look up the address.

| Control | Result |
| --- | --- |
| Copy answer | Copies the answer text to the clipboard |
| Helpful or Not helpful | Records one vote. Choose the other button to change it or the same button to clear it |
| Search chats | Searches questions and answers in your currently accessible conversations. Results show the first question |
| Trash icon | Confirms deletion of that chat and its ratings |
| New chat | Starts with no prior turns |

## 4. Read the original material

Open **Documents**, then choose a topic. Download an uploaded source or expand a manual article. People is a directory and has no document library.

![HR library showing original files and an expanded annual-leave article](images/library.png)

## 5. Create an employee and link a login

Open **Admin panel → Employees**. Enter a name, unique work email and job title. Choose a manager if applicable. The new profile is searchable in People and starts without topic grants.

![Employee creation form with manager selector](images/employees.png)

Create the corresponding account in the Keycloak hub realm. In **Access**, select the employee and link their Keycloak user UUID. A profile, login and permissions are three separate records. The panel cannot promote someone to administrator.

## 6. Grant and revoke topics

![Ivan has People and HR but neither bank nor Client policies](images/access.png)

Select the correct employee by email. Each checkbox saves immediately. The next protected request uses the new grants. Refresh an already open tab to update the sidebar. Revocation also hides chats involving the revoked topic. It cannot retract information already displayed.

## 7. Assign a bank

![The two bank services are assigned and no free slot remains](images/banks.png)

In **Banks**, choose an unassigned service and enter a unique name. A fresh stack has one slot called bank-01. The fixture loader assigns it to Cedar Bank. This screenshot shows both services in use. Provision an additional instance before adding a third client, following [the service checklist](Operations.md#provision-another-bank).

Binding a bank grants no access automatically. Grant the relevant employees and the document administrator permission under **Access**.

## 8. Publish and maintain sources

![HR indexing panel with file versions, passage counts and upload controls](images/upload.png)

1. Choose **Admin panel → Documents** and verify the selected topic before choosing a file.
2. Choose a text PDF, DOCX or XLSX up to 10 MiB and press **Upload and index**.
3. Confirm its name, version and passage count. Check a known answer and open its citation.
4. To replace a source, upload the same name and confirm. The previous version is removed after indexing succeeds. Use **Delete** to remove the file and its index.
5. For a short procedure use **Manual entries**. Enter a title, text and comma-separated keywords. Choose **Publish document**. Manual entries use keyword search.

A topic member can open the whole original. Use sanitized documents only. See [format limits](Data.md#file-ingestion).

## 9. Interpret monitoring

![Monitoring with latency, GPU, requests by topic and helpfulness counts](images/monitoring.png)

**Admin panel → Monitoring** refreshes every five seconds. Request metrics use the latest 10,000 recorded events in the previous 24 hours. GPU readings are live. P95 is the elapsed time at or below which 95% of successful requests completed.

A multi-topic question counts once in the total and once for each contributing topic. A vote also contributes to each involved topic. Ratings use the last 24 hours by vote update time. The breakdown helps locate weak answers without showing chat text. Recent activity below the chart shows the most recent 25 events. The screenshot omits user identifiers.
