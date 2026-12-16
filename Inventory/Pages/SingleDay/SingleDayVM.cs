using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using DataBase.Data;
using DataBase.Data.Get;
using DataBase.Data.Save;
using DataBase.Helper;
using DataBase.Model.EntitiesInventory;
using DataBase.Model.EntitiesServer;
using DataBase.Model.SourceGenerator;

using Shared.Data;
using Shared.Helper;
using Shared.Pages.UpdateDifference;

using System.Collections;

namespace Inventory.Pages.SingleDay
{
    public partial class SingleDayVM : ObservableObject, IDisposable, IQueryAttributable
    {
        public void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            if (query.TryGetValue(nameof(Day), out object day))
            {
                if (day is Day _day)
                {
                    if (Day is not null)
                    {
                        RemovePropertyChangedEvent();
                    }
                    Day = _day;
                    AddPropertyChangedEvent();
                }
            }
        }

        private Day day;
        public Day Day
        {
            get => day;
            set
            {
                if (SetProperty(ref day, value, nameof(Day)))
                { }
            }
        }
        IList<Cake> _deleteCakes = [];
        SingleDayM singleDayM;
        public SingleDayM SingleDayM
        {
            get => singleDayM;
            set
            {
                if (SetProperty(ref singleDayM, value, nameof(SingleDayM)))
                { }
            }
        }
        static readonly PeriodicTimer lastFastValuePeriodicTimer = new(TimeSpan.FromSeconds(1));
        static (string name, int value, char sign, string message) lastFastValue = new("", 0, ' ', "");
        static int lastFastValueClearTimerValue = 0;

        const char signPlus = '+';
        private readonly IAccessDataBaseAoT _db;
        private readonly ISaveInventoryAoT _saveInventoryAoT;
        private readonly IGetInventoryAoT _get;
        private readonly Data.InventoryApi.ISendDayHttp _sendHttp;
        private readonly DataBase.Service.IUpdateLogService _updateLogService;
        private readonly IGetDriverRoutesAoT _getDriverRoutesAoT;

        public SingleDayVM(IAccessDataBaseAoT db,
            ISaveInventoryAoT saveInventoryAoT,
            IGetInventoryAoT get,
            Data.InventoryApi.ISendDayHttp sendHttp,
            DataBase.Service.IUpdateLogService updateLogService,
            IGetDriverRoutesAoT getDriverRoutesAoT)
        {
            _db = db;
            Day ??= new();
            SingleDayM ??= new();
            ResetLastFastValue();
            _saveInventoryAoT = saveInventoryAoT;
            _get = get;
            _sendHttp = sendHttp;
            _updateLogService = updateLogService;
            _getDriverRoutesAoT = getDriverRoutesAoT;
        }


        public void Dispose()
        {
            lastFastValuePeriodicTimer.Dispose();
            GC.SuppressFinalize(this);
        }



        private void AddPropertyChangedEvent()
        {
            ExecuteSafe_AddPropertyChangedEvent().Forget();
        }
        private async Task ExecuteSafe_AddPropertyChangedEvent()
        {
            try
            {
                if (Day.Id == Guid.Empty)
                {
                    var userId = UserAfterLogin.User.Id.ToByteArray();
                    await _saveInventoryAoT.SaveDay(day, userId);

                    var dayId = Day.Id;
                    foreach (var product in Day.Products)
                    {
                        product.DayId = dayId;
                    }
                }

                Day.PropertyChanged += SingleDayVM_PropertyChanged;
                Day.PropertyChanged += DayHttpUpdate_PropertyChanged;

                for (int i = 0; i < Day.Products.Count; i++)
                {
                    Day.Products[i].PropertyChanged += SingleDayVM_PropertyChanged;
                }
                for (int i = 0; i < Day.Cakes.Count; i++)
                {
                    Day.Cakes[i].PropertyChanged += SingleDayVM_PropertyChanged;
                }
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
        }

        public void RemovePropertyChangedEvent()
        {
            Day.PropertyChanged -= SingleDayVM_PropertyChanged;
            Day.PropertyChanged -= DayHttpUpdate_PropertyChanged;

            for (int i = 0; i < Day.Products.Count; i++)
            {
                Day.Products[i].PropertyChanged -= SingleDayVM_PropertyChanged;
            }
            for (int i = 0; i < Day.Cakes.Count; i++)
            {
                Day.Cakes[i].PropertyChanged -= SingleDayVM_PropertyChanged;
            }
        }
        private bool isPropertyChanged;
        private void SingleDayVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            ExecuteSafe_SingleDayVM_PropertyChanged(sender, e).Forget();
        }
        private async Task ExecuteSafe_SingleDayVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            try
            {
                if (e.PropertyName == nameof(Product.IsExpanded))
                {
                    return;
                }
                var userId = Shared.Helper.UserAfterLogin.User.Id.ToByteArray();
                if (sender is Day day)
                {
                    if (isPropertyChanged)
                    {
                        return;
                    }

                    isPropertyChanged = true;
                    Day.CalculatePrice();
                    await _saveInventoryAoT.SaveDay(day, userId);
                    isPropertyChanged = false;
                }
                if (sender is Product product)
                {
                    if (isPropertyChanged)
                    {
                        return;
                    }
                    isPropertyChanged = true;
                    product.CalculatePrice();
                    Day.CalculatePrice();
                    if (product.DayId == Guid.Empty)
                    {
                        product.DayId = Day.Id;
                    }
                    await _saveInventoryAoT.SaveProduct(product, userId);
                    await _saveInventoryAoT.SaveDay(Day, userId);
                    isPropertyChanged = false;
                }
                if (sender is Cake cake)
                {
                    if (e.PropertyName == nameof(Cake.IsSell))
                    {
                        Day.CalculatePrice();
                        if (cake.DayId == Guid.Empty)
                        {
                            cake.DayId = Day.Id;
                        }
                        await _saveInventoryAoT.SaveCake(cake, userId);
                        await _saveInventoryAoT.SaveDay(Day, userId);
                    }
                }

            }
            catch (Exception ex)
            {
                isPropertyChanged = false;
                _db.SaveLogExtension(ex);
            }
        }

        private CancellationTokenSource _sendHttpCancellationToken;
        private void DayHttpUpdate_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            ExecuteSafe_DayHttpUpdate_PropertyChanged(sender, e).Forget();
        }
        private async Task ExecuteSafe_DayHttpUpdate_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (SingleDayM.IsModelSend)
            {
                return;
            }
            if (_sendHttpCancellationToken is null || _sendHttpCancellationToken.IsCancellationRequested)
            {
                _sendHttpCancellationToken?.Dispose();
                _sendHttpCancellationToken = new CancellationTokenSource();
            }
            try
            {
                SingleDayM.IsModelSend = true;
                bool flowControl = await SendDay();
                if (!flowControl)
                {
                    return;
                }
            }
            catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException || !ex.CancellationToken.IsCancellationRequested)
            {
                // OBSŁUGA TIMEOUTU: internet jest zbyt wolny lub serwer nie odpowiada
                await Toast.Make("Błąd połączenia Serwer nie odpowiedział w oczekiwanym czasie.").Show();
            }
            catch (TaskCanceledException)
            {
                await Toast.Make("Operacja została anulowana przez użytkownika.").Show();
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
            finally
            {
                SingleDayM.IsModelSend = false;
            }
        }

        private async Task<bool> SendDay(bool skipTimeSpan = false)
        {
            if (!skipTimeSpan)
            {
#if DEBUG
                await Task.Delay(TimeSpan.FromSeconds(15), _sendHttpCancellationToken.Token);
#else
                await Task.Delay(TimeSpan.FromMinutes(15), _sendHttpCancellationToken.Token);
#endif
            }
            var products = Day.Products.Where(x => x.Id != Guid.Empty);
            Day sendDay = new(Day)
            {
                Products = [.. products],
                Cakes = [.. Day.Cakes, .. _deleteCakes],
            };
            _deleteCakes.Clear();
            if (sendDay.Id == Guid.Empty)
            {
                //guid jest dodawany tylko przy zapisie 
                //jeżeli go nie ma dane nie zotały zapisane więc nie można ich wysłać
                return false;
            }

            var message = await _sendHttp.SendDay(sendDay, token: _sendHttpCancellationToken.Token);

            var json = await message.Content.ReadAsStringAsync(_sendHttpCancellationToken.Token);
            if (message.IsSuccessStatusCode)
            {
                var log = System.Text.Json.JsonSerializer.Deserialize(json, SzarotkaJsonSerializerContext.Default.UpdateLog);
                await _updateLogService.Insert(log);
                await Toast.Make("Wysłano").Show();
            }
            else if (message.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                await Toast.Make("Wystąpił konflikt").Show();
                var serverDay = System.Text.Json.JsonSerializer.Deserialize(json, SzarotkaJsonSerializerContext.Default.Day);
                IList<UpdateDifference> exists = [new() { Server = serverDay, Update = sendDay }];
                var navigationParameter = new Dictionary<string, object>
                     {
                        { nameof(UpdateDifference), exists },
                        {nameof(Action),(Action<IEnumerable>)(async (names)
                        =>
                            {
                                foreach (Day item in names)
                                    {
                                         var updateMessage = await _sendHttp.SendDay(item,forceUpdate:true);
                                         var logForced = System.Text.Json.JsonSerializer.Deserialize(await updateMessage.Content.ReadAsStringAsync(), SzarotkaJsonSerializerContext.Default.UpdateLog);
                                         await _updateLogService.Insert(logForced);
                                         RemovePropertyChangedEvent();
                                         Day = item;
                                         AddPropertyChangedEvent();
                                    }
                            })
                        }
                    };
                await Shell.Current.GoToAsync(nameof(UpdateDifferenceV), navigationParameter);
            }
            else
            {
                message.EnsureSuccessStatusCode();
            }

            return true;
        }

        public async Task ShowCurrentDay()
        {
            await CommunityToolkit.Maui.Alerts.Toast.Make($"Wczytano dzień {Day.SelectedDate.ToShortDateString()}", CommunityToolkit.Maui.Core.ToastDuration.Short).Show();
        }
        static async void ResetLastFastValue()
        {
            while (await lastFastValuePeriodicTimer.WaitForNextTickAsync())
            {
                lastFastValueClearTimerValue--;
                if (lastFastValueClearTimerValue == 0)
                {
                    lastFastValue.value = 0;
                }
            }
        }

        public static void FastChangeProductNumber(Product product, int value, IView snackBar = null)
        {
            if (product is not null)
            {
                product.Number += value;
                ToastMakeFastChange(product, value, "ilość", snackBar);
            }
        }
        public static void FastChangeProductEdit(Product product, int value, IView snackBar = null)
        {
            if (product is not null)
            {

                product.NumberEdit += value;

                ToastMakeFastChange(product, value, "edycja", snackBar);
            }
        }
        public static void FastChangeProductReturn(Product product, int value, IView snackBar = null)
        {
            if (product is not null)
            {
                product.NumberReturn += value;

                ToastMakeFastChange(product, value, "zwrot", snackBar);
            }
        }
        private static void ToastMakeFastChange(Product product, int value, string message, IView snackBar = null)
        {
            if (Math.Sign(lastFastValue.value) != Math.Sign(value))
            {
                lastFastValue.value = 0;
            }
            if (lastFastValue.name == product.Name.Name)
            {
                lastFastValue.value += value;
            }
            else
            {
                lastFastValue.value = value;
                lastFastValue.name = product.Name.Name;
            }
            if (lastFastValue.message != message)
            {
                lastFastValue.value = value;
            }


            lastFastValueClearTimerValue = 10;
            char sign = value > 0 ? signPlus : ' ';
            lastFastValue.message = message;
            var toastMessage = $"{product.Name.Name} {message} {sign}{lastFastValue.value}";
#if !WINDOWS
            //view.DisplaySnackbar(toastMessage, null, "", TimeSpan.FromSeconds(3), visualOptions: snackBarOptions);
            Toast.Make(toastMessage, duration: CommunityToolkit.Maui.Core.ToastDuration.Short).Show();
#endif
        }





        [RelayCommand]
        void ChangeProductVisibility()
        {
            SingleDayM.ProductIsVisible = true;
            SingleDayM.CakeIsVisible = false;
        }
        [RelayCommand]
        void ChangeCakeVisibility()
        {
            SingleDayM.CakeIsVisible = true;
            SingleDayM.ProductIsVisible = false;
        }



        [RelayCommand]
        static void FastAddProductNumber(Product product)
        {
            SingleDayVM.FastChangeProductNumber(product, 1);
        }
        [RelayCommand]
        static void FastMinusProductNumber(Product product)
        {
            SingleDayVM.FastChangeProductNumber(product, -1);
        }
        [RelayCommand]
        static void FastAddProductEdit(Product product)
        {
            SingleDayVM.FastChangeProductEdit(product, 1);
        }
        [RelayCommand]
        static void FastMinusProductEdit(Product product)
        {
            SingleDayVM.FastChangeProductEdit(product, -1);
        }
        [RelayCommand]
        static void FastAddProductReturn(Product product)
        {
            SingleDayVM.FastChangeProductReturn(product, 1);
        }
        [RelayCommand]
        static void FastMinusProductReturn(Product product)
        {
            SingleDayVM.FastChangeProductReturn(product, -1);
        }


        [RelayCommand]
        async Task SaveDay()
        {
            var userId = Shared.Helper.UserAfterLogin.User.Id.ToByteArray();
            await _saveInventoryAoT.SaveDay(Day, userId);
            var dayId = Day.Id.ToByteArray();
            var taskProducts = new Task[Day.Products.Count];
            for (int i = 0; i < Day.Products.Count; i++)
            {
                Day.Products[i].CalculatePrice();
                Day.Products[i].DayId = new Guid(dayId);
                taskProducts[i] = _saveInventoryAoT.SaveProduct(Day.Products[i], userId);
            }
            await Task.WhenAll(taskProducts);

            var taskCakes = new Task[Day.Cakes.Count];
            for (int i = 0; i < Day.Cakes.Count; i++)
            {
                Day.Cakes[i].DayId = new Guid(dayId);
                taskCakes[i] = _saveInventoryAoT.SaveCake(day.Cakes[i], userId);
            }
            await Task.WhenAll(taskCakes);
            Day.CalculatePrice();
            await _saveInventoryAoT.SaveDay(Day, userId);
        }

        [RelayCommand]
        async Task AddCake()
        {
            try
            {
                if (Day is null)
                {
                    return;
                }
                if (Day.Cakes is null)
                {
                    Day.Cakes = [];
                }

                var response = await Shell.Current.DisplayPromptAsync("Ciasto", "Podaj cenę ciasta", "Tak", "Anuluj", keyboard: Keyboard.Numeric);

                if (string.IsNullOrWhiteSpace(response))
                {
                    return;
                }
                response = response.Replace('.', ',');
                if (decimal.TryParse(response, DataBase.Helper.Constants.CultureInfo, out decimal value))
                {
                    var cake = new Cake
                    {
                        PriceDecimal = value,
                        DayId = Day.Id,
                        Index = Day.Cakes.Count + 1,
                        IsSell = true
                    };
                    cake.PropertyChanged += SingleDayVM_PropertyChanged;
                    Day.Cakes.Add(cake);
                    Day.CalculatePrice();
                    await CommunityToolkit.Maui.Alerts.Toast.Make($"Dodano ciasto z ceną {value}", CommunityToolkit.Maui.Core.ToastDuration.Short).Show();
                    await _saveInventoryAoT.SaveCake(cake, UserAfterLogin.User.Id.ToByteArray());
                }
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
        }

        [RelayCommand]
        void DeleteCake(Cake cake)
        {
            try
            {
                if (Day is null)
                {
                    return;
                }
                if (Day.Cakes is null)
                {
                    return;
                }
                Day.Cakes.Remove(cake);
                cake.IsDelete = true;
                cake.IsSell = false;
                _deleteCakes.Add(cake);
                Day.CalculatePrice();
                _saveInventoryAoT.SaveCake(cake, UserAfterLogin.User.Id.ToByteArray());
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
        }

        [RelayCommand]
        async Task AddPriceMoneyFromClipboard()
        {
            if (Clipboard.Default.HasText)
            {
                var paste = await Clipboard.Default.GetTextAsync();

                if (decimal.TryParse(paste, out decimal result))
                {
                    Day.TotalPriceMoneyDecimal = result;
                    await _saveInventoryAoT.SaveDay(Day, Shared.Helper.UserAfterLogin.User.Id.ToByteArray());
                }
            }
        }

        [RelayCommand]
        void RefreshListOfProduct()
        {
            try
            {
                bool needToSort = false;
                for (int i = 0; i < Day.Products.Count; i++)
                {
                    Day.Products[i].CalculatePrice();
                    if (Day.Products[i].Name.Arrangement <= i)
                    {
                        needToSort = true;
                    }
                }
                Day.CalculatePrice();

                if (needToSort)
                {
                    var products = Day.Products.OrderBy(x => x.Name.Arrangement).ToArray();
                    Day.Products.Clear();
                    foreach (var item in products)
                    {
                        Day.Products.Add(item);
                    }
                }
                RemovePropertyChangedEvent();
                AddPropertyChangedEvent();
            }
            catch (Exception ex) { _db.SaveLogExtension(ex); }
            finally { SingleDayM.ProductIsRefreshing = false; }
        }


        [RelayCommand]
        async Task ChangeProductPrice(Product product)
        {
            try
            {
                IList<(ProductName Name, IList<ProductPrice> Prices)> allProducts = await _get.EmptyProductsNameAndPrices();
                var (Name, Prices) = allProducts.FirstOrDefault(x => x.Name.Id == product.Name.Id);

                string[] priceArray = [.. Prices.Select(x => x.PriceDecimal.ToString()), "Nowa"];


                var result = await Shell.Current.DisplayActionSheetAsync("Zmiana ceny",
                                                                    "Anuluj",
                                                                    null, priceArray);
                if (result is null)
                {
                    return;
                }
                if (result == "Anuluj")
                {
                    return;
                }
                if (result == "Nowa")
                {
                    var listProduct = new Pages.Products.ListProduct.ListProductM()
                    {
                        Name = Name,
                        Prices = [.. Prices],
                    };
                    listProduct.SetActualPrice();

                    await Shell.Current.GoToAsync($"{nameof(Pages.Products.ListProduct.AddEdit.AddEditProductV)}?",
                        new Dictionary<string, object>()
                        {
                            [nameof(Pages.Products.ListProduct.ListProductM)] = listProduct
                        });
                    return;
                }

                if (decimal.TryParse(result, out decimal selectedPrice))
                {
                    ProductPrice price = Prices.OrderByDescending(x => x.CreatedTicks).FirstOrDefault(x => x.PriceDecimal == selectedPrice);
                    if (price is not null)
                    {
                        product.ProductPriceId = price.Id;
                        product.Price = price;
                        await _saveInventoryAoT.SaveProduct(product, Shared.Helper.UserAfterLogin.User.Id.ToByteArray());
                        await Toast.Make($"Cena {product.Name.Name} została zmieniona na {price.PriceDecimal}", CommunityToolkit.Maui.Core.ToastDuration.Short).Show();
                    }
                }
                RefreshListOfProduct();
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
        }

        [RelayCommand]
        async Task DeleteSelectedProduct(Product product)
        {
            try
            {
                var result = await Shell.Current.DisplayAlertAsync("Usuwanie", $"Czy chcesz usunąć produkt : {product.Name.Name}", "Tak", "nie");
                if (!result)
                    return;

                product.IsDelete = true;
                await Shell.Current.DisplayAlertAsync("Usuwanie", $"Produkt {product.Name.Name} został usunięty", "Ok");
                await _saveInventoryAoT.SaveProduct(product, Shared.Helper.UserAfterLogin.User.Id.ToByteArray());
                RefreshListOfProduct();
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
        }

        [RelayCommand]
        async Task AddProduct()
        {
            try
            {
                IList<(ProductName Name, IList<ProductPrice> Prices)> allProducts = await _get.EmptyProductsNameAndPrices();

                var exceptNames = Day.Products.Where(z => !z.IsDelete).Select(x => x.Name);
                var selectedProducts = allProducts.Select(x => x.Name).Except(exceptNames);

                string[] products = [.. selectedProducts.Select(x => x.Name), "Dodaj nowy"];

                var result = await Shell.Current.DisplayActionSheetAsync("Dodaj produkt z list",
                                                                    "Anuluj",
                                                                    null,
                                                                    products);
                if (result is null)
                    return;
                if (result == "Anuluj")
                    return;

                if (result == "Dodaj nowy")
                {
                    await Shell.Current.GoToAsync($"{nameof(Pages.Products.ListProduct.AddEdit.AddEditProductV)}?",
                        new Dictionary<string, object>()
                        {
                            [nameof(Pages.Products.ListProduct.ListProductM)] = new Pages.Products.ListProduct.ListProductM()
                        });
                    return;
                }

                (ProductName Name, IList<ProductPrice> Prices)? selectedProduct = allProducts.FirstOrDefault(x => x.Name.Name == result);

                if (selectedProduct is not null)
                {
                    var existingProduct = Day.Products.FirstOrDefault(x => x.Name.Id == selectedProduct.Value.Name.Id);
                    if (existingProduct is not null)
                    {
                        existingProduct.IsDelete = false;
                        RefreshListOfProduct();
                        return;
                    }

                    var lastUpdateDay = await _get.Day(Day.Id);

                    var lastSavedProduct = lastUpdateDay.Products.FirstOrDefault(x => x.Name.Id == selectedProduct.Value.Name.Id);

                    if (lastSavedProduct is not null)
                    {
                        lastSavedProduct.IsDelete = false;
                        Day.Products.Add(lastSavedProduct);
                        RefreshListOfProduct();
                        return;
                    }
                    var price = selectedProduct.Value.Prices.OrderByDescending(x => x.CreatedTicks).FirstOrDefault();
                    Product product = new()
                    {
                        Name = selectedProduct.Value.Name,
                        ProductNameId = selectedProduct.Value.Name.Id,
                        Price = price,
                        ProductPriceId = price.Id,
                    };
                    Day.Products.Add(product);
                    RefreshListOfProduct();
                }
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }

        }


        [RelayCommand]
        void SortCakesAfterPrice()
        {
            if (SingleDayM.CakeSortPriceRotateX == 0)
            {
                SingleDayM.CakeSortPriceRotateX = 180;
                Day.Cakes = new(Day.Cakes.OrderBy(x => x.Price));
            }
            else
            {
                SingleDayM.CakeSortPriceRotateX = 0;
                Day.Cakes = new(Day.Cakes.OrderByDescending(x => x.Price));
            }
            SingleDayM.CakeAllIsVisible = false;
        }

        [RelayCommand]
        void SortCakesAfterDate()
        {
            if (SingleDayM.CakeSortDateRotateX == 0)
            {
                SingleDayM.CakeSortDateRotateX = 180;
                Day.Cakes = new(Day.Cakes.OrderBy(x => x.CreatedTicks));
            }
            else
            {
                SingleDayM.CakeSortDateRotateX = 0;
                Day.Cakes = new(Day.Cakes.OrderByDescending(x => x.CreatedTicks));
            }
            SingleDayM.CakeAllIsVisible = false;
        }

        private Product lastProductHideElseExpanded = new();
        [RelayCommand]
        void HideElseExpanded(Product product)
        {
            if (product.IsExpanded)
            {
                product.IsExpanded = false;
                return;
            }

            product.IsExpanded = true;
            if (lastProductHideElseExpanded.ProductNameId == product.ProductNameId)
            {
                return;
            }
            lastProductHideElseExpanded.IsExpanded = false;
            lastProductHideElseExpanded = product;
        }

        [RelayCommand]
        async Task SetFullReturn(Product product)
        {
            if (product is not null)
            {
                product.NumberReturn = product.Number + product.NumberEdit;
                await Toast.Make($"{product.Name.Name} zwrot {product.NumberReturn}", duration: CommunityToolkit.Maui.Core.ToastDuration.Short).Show();
                await _saveInventoryAoT.SaveProduct(product, Shared.Helper.UserAfterLogin.User.Id.ToByteArray());
            }
        }


        [RelayCommand]
        void CancelSendDay()
        {
            _sendHttpCancellationToken?.Cancel();
            SingleDayM.IsModelSend = false;
        }


        [RelayCommand]
        async Task ForcedSendDay()
        {
            if (_sendHttpCancellationToken is null || _sendHttpCancellationToken.IsCancellationRequested)
            {
                _sendHttpCancellationToken?.Dispose();
                _sendHttpCancellationToken = new CancellationTokenSource();
            }
            try
            {
                SingleDayM.IsModelSend = true;
                bool flowControl = await SendDay(true);
                if (!flowControl)
                {
                    return;
                }
            }
            catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException || !ex.CancellationToken.IsCancellationRequested)
            {
                // OBSŁUGA TIMEOUTU: internet jest zbyt wolny lub serwer nie odpowiada
                await Toast.Make("Błąd połączenia Serwer nie odpowiedział w oczekiwanym czasie.").Show();
            }
            catch (TaskCanceledException)
            {
                await Toast.Make("Operacja została anulowana przez użytkownika.").Show();
            }
            catch (Exception ex)
            {
                _db.SaveLogExtension(ex);
            }
            finally
            {
                SingleDayM.IsModelSend = false;
            }
        }



        [RelayCommand]
        async Task ChangeSelectedRoute()
        {
            var routes = await _getDriverRoutesAoT.Routes();

            var result = await Shell.Current.DisplayActionSheetAsync("Wybierz trasę",
                                                                "Anuluj",
                                                                null,
                                                                [.. routes.Select(x => x.Name)]);
            if (result is null)
            {
                return;
            }
            if (result == "Anuluj")
            {
                return;
            }
            var selectedRoute = routes.FirstOrDefault(x => x.Name == result);

            if (selectedRoute is not null)
            {
                Day.SelectedRoute = selectedRoute.Id;
            }
        }
    }
}

