using System.Collections.Generic;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using MatrX.Models;

namespace MatrX.ViewModels
{
    /// <summary>
    /// ViewModel for the Contacts view
    /// </summary>
    public class ContactsViewModel : INotifyPropertyChanged
    {
        private Contact _selectedContact;
        private string _searchText;
        private string _selectedCategory;
        private ObservableCollection<Contact> _contacts;
        private ObservableCollection<Contact> _filteredContacts;
        private ObservableCollection<string> _categories;
        
        /// <summary>
        /// Gets or sets the currently selected contact
        /// </summary>
        public Contact SelectedContact
        {
            get => _selectedContact;
            set
            {
                if (_selectedContact != value)
                {
                    _selectedContact = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the search text for filtering contacts
        /// </summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText != value)
                {
                    _searchText = value;
                    OnPropertyChanged();
                    FilterContacts();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the currently selected category
        /// </summary>
        public string SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (_selectedCategory != value)
                {
                    _selectedCategory = value;
                    OnPropertyChanged();
                    FilterContacts();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the collection of all contacts
        /// </summary>
        public ObservableCollection<Contact> Contacts
        {
            get => _contacts;
            set
            {
                if (_contacts != value)
                {
                    _contacts = value;
                    OnPropertyChanged();
                    FilterContacts();
                }
            }
        }
        
        /// <summary>
        /// Gets the collection of filtered contacts
        /// </summary>
        public ObservableCollection<Contact> FilteredContacts
        {
            get => _filteredContacts;
            private set
            {
                if (_filteredContacts != value)
                {
                    _filteredContacts = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the collection of available categories
        /// </summary>
        public ObservableCollection<string> Categories
        {
            get => _categories;
            private set
            {
                if (_categories != value)
                {
                    _categories = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Initializes a new instance of the ContactsViewModel class
        /// </summary>
        public ContactsViewModel()
        {
            // Initialize collections
            Contacts = new ObservableCollection<Contact>();
            FilteredContacts = new ObservableCollection<Contact>();
            Categories = new ObservableCollection<string>();
            
            // Add "All" category
            Categories.Add("All");
            SelectedCategory = "All";
            
            // Load sample data
            LoadSampleData();
        }
        
        /// <summary>
        /// Filters the contacts based on search text and selected category
        /// </summary>
        private void FilterContacts()
        {
            if (Contacts == null)
                return;
            
            // Initialize FilteredContacts if it's null
            if (FilteredContacts == null)
                FilteredContacts = new ObservableCollection<Contact>();
            else
                FilteredContacts.Clear();
            
            var query = Contacts.AsEnumerable();
            
            // Apply category filter
            if (!string.IsNullOrEmpty(SelectedCategory) && SelectedCategory != "All")
            {
                query = query.Where(c => c.Categories.Contains(SelectedCategory));
            }
            
            // Apply search filter
            if (!string.IsNullOrEmpty(SearchText))
            {
                string searchLower = SearchText.ToLower();
                
                query = query.Where(c => 
                    c.FirstName?.ToLower().Contains(searchLower) == true ||
                    c.LastName?.ToLower().Contains(searchLower) == true ||
                    c.Email?.ToLower().Contains(searchLower) == true ||
                    c.Phone?.ToLower().Contains(searchLower) == true ||
                    c.Company?.ToLower().Contains(searchLower) == true);
            }
            
            // Add filtered contacts to the collection
            foreach (var contact in query)
            {
                FilteredContacts.Add(contact);
            }
        }
        
        /// <summary>
        /// Updates the available categories based on the contacts
        /// </summary>
        private void UpdateCategories()
        {
            // Save current selection
            string currentCategory = SelectedCategory;
            
            // Clear and add "All" category
            Categories.Clear();
            Categories.Add("All");
            
            // Add unique categories from all contacts
            foreach (var category in Contacts
                .SelectMany(c => c.Categories)
                .Where(cat => !string.IsNullOrEmpty(cat))
                .Distinct()
                .OrderBy(cat => cat))
            {
                Categories.Add(category);
            }
            
            // Restore selection or default to "All"
            SelectedCategory = Categories.Contains(currentCategory) ? currentCategory : "All";
        }
        
        /// <summary>
        /// Adds a new contact
        /// </summary>
        /// <param name="contact">The contact to add</param>
        public void AddContact(Contact contact)
        {
            if (contact != null)
            {
                Contacts.Add(contact);
                UpdateCategories();
                FilterContacts();
            }
        }
        
        /// <summary>
        /// Removes a contact
        /// </summary>
        /// <param name="contact">The contact to remove</param>
        /// <returns>True if the contact was removed, false otherwise</returns>
        public bool RemoveContact(Contact contact)
        {
            if (contact != null && Contacts.Contains(contact))
            {
                bool removed = Contacts.Remove(contact);
                
                if (removed)
                {
                    if (SelectedContact == contact)
                    {
                        SelectedContact = null;
                    }
                    
                    UpdateCategories();
                    FilterContacts();
                }
                
                return removed;
            }
            
            return false;
        }
        
        /// <summary>
        /// Loads sample data for contacts
        /// </summary>
        private void LoadSampleData()
        {
            // Create sample contacts
            var contact1 = new Contact
            {
                FirstName = "John",
                LastName = "Smith",
                Email = "john.smith@example.com",
                Phone = "(555) 123-4567",
                JobTitle = "Senior Attorney",
                Company = "Smith & Associates",
                ContactType = ContactType.Client
            };
            contact1.Categories.Add("Clients");
            contact1.Categories.Add("VIP");
            
            var contact2 = new Contact
            {
                FirstName = "Jane",
                LastName = "Doe",
                Email = "jane.doe@example.com",
                Phone = "(555) 234-5678",
                JobTitle = "Marketing Director",
                Company = "Acme Corp",
                ContactType = ContactType.Client
            };
            contact2.Categories.Add("Clients");
            
            var contact3 = new Contact
            {
                FirstName = "Michael",
                LastName = "Johnson",
                Email = "michael.johnson@example.com",
                Phone = "(555) 345-6789",
                JobTitle = "CEO",
                Company = "Johnson Enterprises",
                ContactType = ContactType.Client
            };
            contact3.Categories.Add("Clients");
            contact3.Categories.Add("VIP");
            
            var contact4 = new Contact
            {
                FirstName = "Emily",
                LastName = "Williams",
                Email = "emily.williams@example.com",
                Phone = "(555) 456-7890",
                JobTitle = "Paralegal",
                Company = "Legal Solutions Inc.",
                ContactType = ContactType.Person
            };
            contact4.Categories.Add("Staff");
            
            var contact5 = new Contact
            {
                FirstName = "David",
                LastName = "Brown",
                Email = "david.brown@example.com",
                Phone = "(555) 567-8901",
                JobTitle = "IT Manager",
                Company = "Tech Support Co.",
                ContactType = ContactType.Vendor
            };
            contact5.Categories.Add("Vendors");
            
            var contact6 = new Contact
            {
                FirstName = "Sarah",
                LastName = "Miller",
                Email = "sarah.miller@example.com",
                Phone = "(555) 678-9012",
                JobTitle = "Financial Advisor",
                Company = "Financial Services LLC",
                ContactType = ContactType.Partner
            };
            contact6.Categories.Add("Partners");
            
            // Add contacts to collection
            Contacts.Add(contact1);
            Contacts.Add(contact2);
            Contacts.Add(contact3);
            Contacts.Add(contact4);
            Contacts.Add(contact5);
            Contacts.Add(contact6);
            
            // Update categories and filter contacts
            UpdateCategories();
            FilterContacts();
        }
        
        #region INotifyPropertyChanged
        
        public event PropertyChangedEventHandler? PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        
        #endregion
    }
}
